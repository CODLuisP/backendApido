using Dapper;
using System.Data;
using System.Text.RegularExpressions;
using VelsatBackendAPI.Model;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // DefaultConnection (esquema gts): device, eventdata, historicos, conductor_telemetria y conduccion_config.
    // SecondConnection: las tablas depuradas que lista historicos (mismas columnas que eventdata).
    public partial class ConduccionEficienteRepository : IConduccionEficienteRepository
    {
        private static readonly Regex NombreTabla = new("^[A-Za-z0-9_.]+$", RegexOptions.Compiled);

        // Odómetro (io87), combustible (io83) y RPM (io85) se leen siempre de attributes: las columnas io* no se llenan.
        private const string Columnas = @"deviceID AS Placa, `timestamp` AS Timestamp, speedKPH AS SpeedKph, ignition AS Ignicion,
            latitude AS Latitude, longitude AS Longitude,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io87')) AS UNSIGNED) AS Odometro,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io83')) AS UNSIGNED) AS Combustible,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io85')) AS UNSIGNED) AS Rpm,
            JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.driverUniqueId')) AS Conductor";

        private const string ColumnasCombustible = @"`timestamp` AS Timestamp, speedKPH AS SpeedKph, latitude AS Latitude, longitude AS Longitude,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io87')) AS UNSIGNED) AS Odometro,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io83')) AS UNSIGNED) AS Combustible,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io89')) AS UNSIGNED) AS NivelTanque,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io85')) AS UNSIGNED) AS Rpm";

        private const string ColumnasIgnicion = @"`timestamp` AS Timestamp, ignition AS Ignicion, speedKPH AS SpeedKph,
            latitude AS Latitude, longitude AS Longitude,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io85')) AS UNSIGNED) AS Rpm";

        private const string ColumnasPosicion = @"`timestamp` AS Timestamp, speedKPH AS SpeedKph,
            latitude AS Latitude, longitude AS Longitude, address AS Address";

        private const string ColumnasViaje = @"`timestamp` AS Timestamp, ignition AS Ignicion, speedKPH AS SpeedKph, latitude AS Latitude, longitude AS Longitude,
            address AS Address, odometerKM AS OdometroGpsKm,
            CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io87')) AS UNSIGNED) AS Odometro,
            JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.driverUniqueId')) AS Conductor";

        private readonly IDbConnection _defaultConnection;
        private readonly IDbConnection _secondConnection;
        private readonly IDbTransaction? _defaultTransaction;
        private readonly IDbTransaction? _secondTransaction;

        public ConduccionEficienteRepository(
            IDbConnection defaultConnection, IDbConnection secondConnection,
            IDbTransaction? defaultTransaction, IDbTransaction? secondTransaction)
        {
            _defaultConnection = defaultConnection;
            _secondConnection = secondConnection;
            _defaultTransaction = defaultTransaction;
            _secondTransaction = secondTransaction;
        }

        public async Task<List<string>> GetPlacas(string codusuario) =>
            (await _defaultConnection.QueryAsync<string>(
                "SELECT deviceID FROM device WHERE accountID = @Codusuario AND telemetria = 1 ORDER BY deviceID",
                new { Codusuario = codusuario }, transaction: _defaultTransaction)).ToList();

        public async Task<List<RegistroConduccion>> GetRegistros(
            string codusuario, IReadOnlyCollection<string> placas, long desdeUnix, long hastaUnix)
        {
            if (placas.Count == 0) return new List<RegistroConduccion>();

            var registros = await Consultar<RegistroConduccion>(
                Columnas, "deviceID IN @Placas", new { Placas = placas }, codusuario, desdeUnix, hastaUnix);

            return registros
                .GroupBy(r => (r.Placa, r.Timestamp))
                .Select(g => g.First())
                .OrderBy(r => r.Placa).ThenBy(r => r.Timestamp)
                .ToList();
        }

        public async Task<List<RegistroIgnicion>> GetRegistrosIgnicion(
            string codusuario, string placa, long desdeUnix, long hastaUnix)
        {
            var registros = await Consultar<RegistroIgnicion>(
                ColumnasIgnicion, "deviceID = @Placa", new { Placa = placa }, codusuario, desdeUnix, hastaUnix);

            return registros
                .GroupBy(r => r.Timestamp)
                .Select(g => g.First())
                .OrderBy(r => r.Timestamp)
                .ToList();
        }

        public async Task<bool> PlacaEsDeCuenta(string codusuario, string placa) =>
            await _defaultConnection.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM device WHERE accountID = @Codusuario AND deviceID = @Placa",
                new { Codusuario = codusuario, Placa = placa }, transaction: _defaultTransaction) > 0;

        public async Task<List<RegistroPosicion>> GetRegistrosPosicion(
            string codusuario, string placa, long desdeUnix, long hastaUnix)
        {
            var registros = await Consultar<RegistroPosicion>(
                ColumnasPosicion, "deviceID = @Placa", new { Placa = placa }, codusuario, desdeUnix, hastaUnix);

            return registros
                .GroupBy(r => r.Timestamp)
                .Select(g => g.First())
                .OrderBy(r => r.Timestamp)
                .ToList();
        }

        public async Task<List<RegistroViaje>> GetRegistrosViaje(
            string codusuario, string placa, long desdeUnix, long hastaUnix)
        {
            var registros = await Consultar<RegistroViaje>(
                ColumnasViaje, "deviceID = @Placa", new { Placa = placa }, codusuario, desdeUnix, hastaUnix);

            return registros
                .GroupBy(r => r.Timestamp)
                .Select(g => g.First())
                .OrderBy(r => r.Timestamp)
                .ToList();
        }

        public async Task<List<RegistroCombustible>> GetRegistrosCombustible(
            string codusuario, string placa, long desdeUnix, long hastaUnix)
        {
            var registros = await Consultar<RegistroCombustible>(
                ColumnasCombustible, "deviceID = @Placa", new { Placa = placa }, codusuario, desdeUnix, hastaUnix);

            return registros
                .GroupBy(r => r.Timestamp)
                .Select(g => g.First())
                .OrderBy(r => r.Timestamp)
                .ToList();
        }

        // Siempre eventdata (la depuración puede atrasarse) y además las tablas depuradas que se cruzan
        // con el rango. Quien llama quita los registros repetidos entre ambos lados.
        private async Task<List<T>> Consultar<T>(
            string columnas, string filtro, object filtroParametros, string codusuario, long desdeUnix, long hastaUnix)
        {
            var parametros = new DynamicParameters(filtroParametros);
            parametros.Add("Codusuario", codusuario);
            parametros.Add("Desde", desdeUnix);
            parametros.Add("Hasta", hastaUnix);

            string Sql(string tabla) => $@"SELECT {columnas} FROM {tabla}
                                           WHERE accountID = @Codusuario AND {filtro}
                                             AND `timestamp` BETWEEN @Desde AND @Hasta";

            var registros = (await _defaultConnection.QueryAsync<T>(
                Sql("eventdata"), parametros, transaction: _defaultTransaction)).ToList();

            var tablas = (await _defaultConnection.QueryAsync<Historicos>(
                "SELECT tabla FROM historicos WHERE timeini <= @Hasta AND timefin >= @Desde",
                new { Desde = desdeUnix, Hasta = hastaUnix }, transaction: _defaultTransaction)).ToList();

            foreach (var tabla in tablas)
            {
                // El nombre sale de la base de datos, pero se valida porque va dentro del SQL.
                if (!NombreTabla.IsMatch(tabla.Tabla))
                {
                    throw new InvalidOperationException($"Nombre de tabla histórica no válido: {tabla.Tabla}");
                }

                registros.AddRange(await _secondConnection.QueryAsync<T>(
                    Sql(tabla.Tabla), parametros, transaction: _secondTransaction));
            }

            return registros;
        }

        public async Task<List<ConductorRegistrado>> GetConductores(string codusuario, IReadOnlyCollection<string> codigos)
        {
            if (codigos.Count == 0) return new List<ConductorRegistrado>();

            const string sql = @"SELECT id AS Id, codigo_ibutton AS CodigoIbutton, nombres AS Nombres, apellidos AS Apellidos
                                 FROM conductor_telemetria
                                 WHERE codusuario = @Codusuario AND codigo_ibutton IN @Codigos";

            return (await _defaultConnection.QueryAsync<ConductorRegistrado>(sql,
                new { Codusuario = codusuario, Codigos = codigos }, transaction: _defaultTransaction)).ToList();
        }

        public Task<ConduccionConfig?> GetConfig(string codusuario) =>
            _defaultConnection.QuerySingleOrDefaultAsync<ConduccionConfig?>(
                @"SELECT pts_frenada AS PtsFrenada, pts_aceleracion AS PtsAceleracion, pts_giro AS PtsGiro,
                         pts_exceso AS PtsExceso, vel_alta_kmh AS VelAltaKmh, rpm_max AS RpmMax, km_minimo AS KmMinimo
                  FROM conduccion_config WHERE codusuario = @Codusuario",
                new { Codusuario = codusuario }, transaction: _defaultTransaction);

        public async Task GuardarConfig(string codusuario, ConduccionConfig config)
        {
            const string sql = @"INSERT INTO conduccion_config (codusuario, pts_frenada, pts_aceleracion, pts_giro, pts_exceso, vel_alta_kmh, rpm_max, km_minimo)
                                 VALUES (@Codusuario, @PtsFrenada, @PtsAceleracion, @PtsGiro, @PtsExceso, @VelAltaKmh, @RpmMax, @KmMinimo)
                                 ON DUPLICATE KEY UPDATE pts_frenada = VALUES(pts_frenada), pts_aceleracion = VALUES(pts_aceleracion),
                                     pts_giro = VALUES(pts_giro), pts_exceso = VALUES(pts_exceso),
                                     vel_alta_kmh = VALUES(vel_alta_kmh), rpm_max = VALUES(rpm_max), km_minimo = VALUES(km_minimo)";

            await _defaultConnection.ExecuteAsync(sql, new
            {
                Codusuario = codusuario,
                config.PtsFrenada, config.PtsAceleracion, config.PtsGiro, config.PtsExceso,
                config.VelAltaKmh, config.RpmMax, config.KmMinimo
            }, transaction: _defaultTransaction);
        }
    }
}
