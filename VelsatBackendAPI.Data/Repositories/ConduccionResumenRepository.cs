using Dapper;
using System.Data;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // DefaultConnection (esquema gts): device, eventdata, conduccion_resumen_diario y conduccion_resumen_control.
    public class ConduccionResumenRepository : IConduccionResumenRepository
    {
        private readonly IDbConnection _connection;
        private readonly IDbTransaction? _transaction;

        public ConduccionResumenRepository(IDbConnection connection, IDbTransaction? transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        public async Task<List<string>> GetCuentasConTelemetria() =>
            (await _connection.QueryAsync<string>(
                "SELECT DISTINCT accountID FROM device WHERE telemetria = 1", transaction: _transaction)).ToList();

        public async Task<List<string>> GetPlacasConTelemetria(string codusuario) =>
            (await _connection.QueryAsync<string>(
                "SELECT deviceID FROM device WHERE accountID = @Codusuario AND telemetria = 1 ORDER BY deviceID",
                new { Codusuario = codusuario }, transaction: _transaction)).ToList();

        public async Task<List<LecturaCan>> GetLecturasCan(
            string codusuario, IReadOnlyCollection<string> placas, long desdeUnix, long hastaUnix)
        {
            if (placas.Count == 0) return new List<LecturaCan>();

            // Se toma una hora antes del inicio para poder calcular el primer tramo del día.
            const string sql = @"SELECT deviceID AS Placa, `timestamp` AS Timestamp,
                                        CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io83')) AS DECIMAL(20,0)) AS Combustible,
                                        CAST(JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.io85')) AS DECIMAL(10,0)) AS Rpm
                                 FROM eventdata
                                 WHERE accountID = @Codusuario AND deviceID IN @Placas
                                   AND `timestamp` BETWEEN @Desde AND @Hasta
                                   AND (JSON_EXTRACT(attributes, '$.io83') IS NOT NULL OR JSON_EXTRACT(attributes, '$.io85') IS NOT NULL)
                                 ORDER BY deviceID, `timestamp`";

            return (await _connection.QueryAsync<LecturaCan>(sql,
                new { Codusuario = codusuario, Placas = placas, Desde = desdeUnix - 3600, Hasta = hastaUnix },
                transaction: _transaction)).ToList();
        }

        public async Task<List<ConduccionResumenControl>> GetControl(string codusuario, DateTime desde, DateTime hasta) =>
            (await _connection.QueryAsync<ConduccionResumenControl>(
                @"SELECT fecha AS Fecha, estado AS Estado, intentos AS Intentos
                  FROM conduccion_resumen_control
                  WHERE codusuario = @Codusuario AND fecha BETWEEN @Desde AND @Hasta",
                new { Codusuario = codusuario, Desde = desde.Date, Hasta = hasta.Date }, transaction: _transaction)).ToList();

        public async Task ReemplazarDia(string codusuario, DateTime fecha, IReadOnlyCollection<ConduccionResumenFila> filas)
        {
            await _connection.ExecuteAsync(
                "DELETE FROM conduccion_resumen_diario WHERE codusuario = @Codusuario AND fecha = @Fecha",
                new { Codusuario = codusuario, Fecha = fecha.Date }, transaction: _transaction);

            if (filas.Count == 0) return;

            const string sql = @"INSERT INTO conduccion_resumen_diario
                (fecha, codusuario, placa, codigo_ibutton, km, seg_conduccion, litros, frenadas, frenadas_alta, aceleraciones, aceleraciones_alta, giros, excesos, seg_ralenti, seg_rpm_exceso)
                VALUES (@Fecha, @Codusuario, @Placa, @CodigoIbutton, @Km, @SegConduccion, @Litros, @Frenadas, @FrenadasAlta, @Aceleraciones, @AceleracionesAlta, @Giros, @Excesos, @SegRalenti, @SegRpmExceso)";

            await _connection.ExecuteAsync(sql, filas, transaction: _transaction);
        }

        public Task<ConduccionConfig?> GetConfig(string codusuario) =>
            _connection.QuerySingleOrDefaultAsync<ConduccionConfig?>(
                @"SELECT pts_frenada AS PtsFrenada, pts_aceleracion AS PtsAceleracion, pts_giro AS PtsGiro,
                         pts_exceso AS PtsExceso, vel_alta_kmh AS VelAltaKmh, rpm_max AS RpmMax, km_minimo AS KmMinimo
                  FROM conduccion_config WHERE codusuario = @Codusuario",
                new { Codusuario = codusuario }, transaction: _transaction);

        public async Task GuardarConfig(string codusuario, ConduccionConfig config)
        {
            const string sql = @"INSERT INTO conduccion_config (codusuario, pts_frenada, pts_aceleracion, pts_giro, pts_exceso, vel_alta_kmh, rpm_max, km_minimo)
                                 VALUES (@Codusuario, @PtsFrenada, @PtsAceleracion, @PtsGiro, @PtsExceso, @VelAltaKmh, @RpmMax, @KmMinimo)
                                 ON DUPLICATE KEY UPDATE pts_frenada = VALUES(pts_frenada), pts_aceleracion = VALUES(pts_aceleracion),
                                     pts_giro = VALUES(pts_giro), pts_exceso = VALUES(pts_exceso),
                                     vel_alta_kmh = VALUES(vel_alta_kmh), rpm_max = VALUES(rpm_max), km_minimo = VALUES(km_minimo)";

            await _connection.ExecuteAsync(sql, new
            {
                Codusuario = codusuario,
                config.PtsFrenada, config.PtsAceleracion, config.PtsGiro, config.PtsExceso, config.VelAltaKmh, config.RpmMax, config.KmMinimo
            }, transaction: _transaction);
        }

        public async Task GuardarControl(string codusuario, DateTime fecha, string estado, string? mensaje)
        {
            // Un error suma un intento; un resultado bueno los reinicia.
            const string sql = @"INSERT INTO conduccion_resumen_control (codusuario, fecha, estado, intentos, mensaje)
                                 VALUES (@Codusuario, @Fecha, @Estado, @Intentos, @Mensaje)
                                 ON DUPLICATE KEY UPDATE estado = VALUES(estado),
                                     intentos = IF(VALUES(estado) = 'E', intentos + 1, 0),
                                     mensaje = VALUES(mensaje)";

            await _connection.ExecuteAsync(sql, new
            {
                Codusuario = codusuario,
                Fecha = fecha.Date,
                Estado = estado,
                Intentos = estado == "E" ? 1 : 0,
                Mensaje = mensaje is { Length: > 500 } ? mensaje[..500] : mensaje
            }, transaction: _transaction);
        }
    }
}
