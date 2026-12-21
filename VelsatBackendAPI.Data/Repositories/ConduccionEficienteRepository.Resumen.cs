using Dapper;
using VelsatBackendAPI.Model;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    public partial interface IConduccionEficienteRepository
    {
        Task<List<RegistroNivel>> GetRegistrosNivel(string codusuario, IReadOnlyCollection<string> placas, long desdeUnix, long hastaUnix);

        // Último odómetro y horas de motor que reportó la unidad.
        Task<LecturaMotor> GetUltimaLectura(string codusuario, string placa);

        Task<List<Mantenimiento>> GetMantenimientos(string codusuario);
        Task<int> InsertarMantenimiento(string codusuario, MantenimientoSolicitud m);
        Task ActualizarMantenimiento(string codusuario, int id, MantenimientoSolicitud m);
        Task<bool> EliminarMantenimiento(string codusuario, int id);

        Task<decimal?> GetPrecioGalon(string codusuario);
        Task<List<UnidadConfig>> GetUnidadesConfig(string codusuario);
        Task GuardarPrecioGalon(string codusuario, decimal? precio);
        Task GuardarUnidadConfig(string codusuario, UnidadConfig unidad);
    }

    public partial class ConduccionEficienteRepository
    {
        private const string ColumnasNivel = @"deviceID AS Placa, `timestamp` AS Timestamp, speedKPH AS SpeedKph,
            latitude AS Latitude, longitude AS Longitude, address AS Address,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io89')) AS UNSIGNED) AS NivelTanque,
            JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.driverUniqueId')) AS Conductor";

        public async Task<List<RegistroNivel>> GetRegistrosNivel(
            string codusuario, IReadOnlyCollection<string> placas, long desdeUnix, long hastaUnix)
        {
            if (placas.Count == 0) return new List<RegistroNivel>();

            var registros = await Consultar<RegistroNivel>(
                ColumnasNivel, "deviceID IN @Placas", new { Placas = placas }, codusuario, desdeUnix, hastaUnix);

            return registros
                .GroupBy(r => (r.Placa, r.Timestamp))
                .Select(g => g.First())
                .OrderBy(r => r.Placa).ThenBy(r => r.Timestamp)
                .ToList();
        }

        public async Task<LecturaMotor> GetUltimaLectura(string codusuario, string placa)
        {
            string Sql(string tabla) => $@"SELECT
                    CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io87')) AS UNSIGNED) AS Odometro,
                    CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io102')) AS UNSIGNED) AS HorasMotor,
                    CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io103')) AS UNSIGNED) AS HorasEquipo
                FROM {tabla} WHERE accountID = @Codusuario AND deviceID = @Placa
                ORDER BY `timestamp` DESC LIMIT 200";

            var parametros = new { Codusuario = codusuario, Placa = placa };
            var lectura = new LecturaMotor();

            void Completar(IEnumerable<LecturaMotor> filas)
            {
                foreach (var f in filas)
                {
                    lectura.Odometro ??= f.Odometro > 0 ? f.Odometro : null;
                    lectura.HorasMotor ??= f.HorasMotor > 0 ? f.HorasMotor : null;
                    lectura.HorasEquipo ??= f.HorasEquipo > 0 ? f.HorasEquipo : null;
                }
            }

            Completar(await _defaultConnection.QueryAsync<LecturaMotor>(
                Sql("eventdata"), parametros, transaction: _defaultTransaction));

            if (lectura.Odometro != null) return lectura;

            // Unidad sin datos recientes: se busca en las tablas depuradas, de la más nueva hacia atrás.
            var tablas = await _defaultConnection.QueryAsync<Historicos>(
                "SELECT tabla FROM historicos ORDER BY timefin DESC LIMIT 3", transaction: _defaultTransaction);

            foreach (var t in tablas)
            {
                if (!NombreTabla.IsMatch(t.Tabla))
                {
                    throw new InvalidOperationException($"Nombre de tabla histórica no válido: {t.Tabla}");
                }

                Completar(await _secondConnection.QueryAsync<LecturaMotor>(
                    Sql(t.Tabla), parametros, transaction: _secondTransaction));

                if (lectura.Odometro != null) break;
            }

            return lectura;
        }

        public async Task<List<Mantenimiento>> GetMantenimientos(string codusuario) =>
            (await _defaultConnection.QueryAsync<Mantenimiento>(
                @"SELECT id AS Id, deviceID AS Placa, servicio AS Servicio, cada_km AS CadaKm, ultimo_km AS UltimoKm,
                         cada_horas AS CadaHoras, ultimo_horas AS UltimoHoras,
                         DATE_FORMAT(ultima_fecha, '%Y-%m-%d') AS UltimaFecha, observacion AS Observacion
                  FROM telemetria_mantenimiento WHERE accountID = @Codusuario",
                new { Codusuario = codusuario }, transaction: _defaultTransaction)).ToList();

        private static object Parametros(string codusuario, int id, MantenimientoSolicitud m) => new
        {
            Codusuario = codusuario, Id = id,
            m.Placa, m.Servicio, m.CadaKm, m.UltimoKm, m.CadaHoras, m.UltimoHoras, m.UltimaFecha, m.Observacion
        };

        public async Task<int> InsertarMantenimiento(string codusuario, MantenimientoSolicitud m) =>
            await _defaultConnection.ExecuteScalarAsync<int>(
                @"INSERT INTO telemetria_mantenimiento
                    (accountID, deviceID, servicio, cada_km, ultimo_km, cada_horas, ultimo_horas, ultima_fecha, observacion)
                  VALUES (@Codusuario, @Placa, @Servicio, @CadaKm, @UltimoKm, @CadaHoras, @UltimoHoras, @UltimaFecha, @Observacion);
                  SELECT LAST_INSERT_ID();",
                Parametros(codusuario, 0, m), transaction: _defaultTransaction);

        public async Task ActualizarMantenimiento(string codusuario, int id, MantenimientoSolicitud m) =>
            await _defaultConnection.ExecuteAsync(
                @"UPDATE telemetria_mantenimiento SET deviceID = @Placa, servicio = @Servicio,
                    cada_km = @CadaKm, ultimo_km = @UltimoKm, cada_horas = @CadaHoras, ultimo_horas = @UltimoHoras,
                    ultima_fecha = @UltimaFecha, observacion = @Observacion
                  WHERE id = @Id AND accountID = @Codusuario",
                Parametros(codusuario, id, m), transaction: _defaultTransaction);

        public async Task<bool> EliminarMantenimiento(string codusuario, int id) =>
            await _defaultConnection.ExecuteAsync(
                "DELETE FROM telemetria_mantenimiento WHERE id = @Id AND accountID = @Codusuario",
                new { Id = id, Codusuario = codusuario }, transaction: _defaultTransaction) > 0;

        public async Task<decimal?> GetPrecioGalon(string codusuario) =>
            await _defaultConnection.QueryFirstOrDefaultAsync<decimal?>(
                "SELECT precio_galon FROM telemetria_cuenta_config WHERE accountID = @Codusuario",
                new { Codusuario = codusuario }, transaction: _defaultTransaction);

        public async Task<List<UnidadConfig>> GetUnidadesConfig(string codusuario) =>
            (await _defaultConnection.QueryAsync<UnidadConfig>(
                @"SELECT deviceID AS Placa, capacidad_tanque_gal AS CapacidadTanqueGal, meta_km_gal AS MetaKmGal
                  FROM telemetria_unidad_config WHERE accountID = @Codusuario",
                new { Codusuario = codusuario }, transaction: _defaultTransaction)).ToList();

        public async Task GuardarPrecioGalon(string codusuario, decimal? precio) =>
            await _defaultConnection.ExecuteAsync(
                @"INSERT INTO telemetria_cuenta_config (accountID, precio_galon) VALUES (@Codusuario, @Precio)
                  ON DUPLICATE KEY UPDATE precio_galon = @Precio",
                new { Codusuario = codusuario, Precio = precio }, transaction: _defaultTransaction);

        public async Task GuardarUnidadConfig(string codusuario, UnidadConfig u) =>
            await _defaultConnection.ExecuteAsync(
                @"INSERT INTO telemetria_unidad_config (accountID, deviceID, capacidad_tanque_gal, meta_km_gal)
                  VALUES (@Codusuario, @Placa, @CapacidadTanqueGal, @MetaKmGal)
                  ON DUPLICATE KEY UPDATE capacidad_tanque_gal = @CapacidadTanqueGal, meta_km_gal = @MetaKmGal",
                new { Codusuario = codusuario, u.Placa, u.CapacidadTanqueGal, u.MetaKmGal },
                transaction: _defaultTransaction);
    }
}
