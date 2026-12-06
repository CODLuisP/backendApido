using Dapper;
using System.Data;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // Vive bajo DefaultConnection (esquema gts): la tabla conductor_telemetria está junto a eventdata,
    // porque el resumen de conducción cruza ambas por (accountID, driverUniqueId).
    public class ConductorTelemetriaRepository : IConductorTelemetriaRepository
    {
        private readonly IDbConnection _defaultConnection;
        private readonly IDbTransaction? _defaultTransaction;

        private const string Columnas = @"id AS Id, codusuario AS Codusuario, codigo_ibutton AS CodigoIbutton,
                                          nombres AS Nombres, apellidos AS Apellidos, dni AS Dni,
                                          telefono AS Telefono, estado AS Estado, puntos AS Puntos,
                                          traccar_driver_id AS TraccarDriverId, traccar_sync AS TraccarSync";

        public ConductorTelemetriaRepository(IDbConnection defaultConnection, IDbTransaction? defaultTransaction)
        {
            _defaultConnection = defaultConnection;
            _defaultTransaction = defaultTransaction;
        }

        public async Task<List<ConductorTelemetria>> GetByUsuario(string codusuario)
        {
            string sql = $@"SELECT {Columnas} FROM conductor_telemetria
                            WHERE codusuario = @Codusuario
                            ORDER BY apellidos, nombres";

            var resultado = await _defaultConnection.QueryAsync<ConductorTelemetria>(
                sql, new { Codusuario = codusuario }, transaction: _defaultTransaction);

            return resultado.ToList();
        }

        public async Task<ConductorTelemetria?> GetById(int id)
        {
            string sql = $"SELECT {Columnas} FROM conductor_telemetria WHERE id = @Id";

            return await _defaultConnection.QueryFirstOrDefaultAsync<ConductorTelemetria>(
                sql, new { Id = id }, transaction: _defaultTransaction);
        }

        // El iButton es único por cuenta (uq_cuenta_ibutton), no en toda la tabla.
        public async Task<bool> ExisteCodigoIbutton(string codusuario, string codigoIbutton, int? excluirId = null)
        {
            const string sql = @"SELECT COUNT(1) FROM conductor_telemetria
                                 WHERE codusuario = @Codusuario
                                   AND codigo_ibutton = @CodigoIbutton
                                   AND (@ExcluirId IS NULL OR id <> @ExcluirId)";

            int total = await _defaultConnection.ExecuteScalarAsync<int>(
                sql, new { Codusuario = codusuario, CodigoIbutton = codigoIbutton, ExcluirId = excluirId },
                transaction: _defaultTransaction);

            return total > 0;
        }

        // El DNI es único por cuenta (uq_cuenta_dni); un DNI vacío (NULL) nunca choca.
        public async Task<bool> ExisteDni(string codusuario, string dni, int? excluirId = null)
        {
            const string sql = @"SELECT COUNT(1) FROM conductor_telemetria
                                 WHERE codusuario = @Codusuario
                                   AND dni = @Dni
                                   AND (@ExcluirId IS NULL OR id <> @ExcluirId)";

            int total = await _defaultConnection.ExecuteScalarAsync<int>(
                sql, new { Codusuario = codusuario, Dni = dni, ExcluirId = excluirId },
                transaction: _defaultTransaction);

            return total > 0;
        }

        public async Task<int> Insert(ConductorTelemetriaRequest conductor)
        {
            const string sql = @"INSERT INTO conductor_telemetria
                                    (codusuario, codigo_ibutton, nombres, apellidos, dni, telefono, estado)
                                 VALUES
                                    (@Codusuario, @CodigoIbutton, @Nombres, @Apellidos, @Dni, @Telefono, @Estado);
                                 SELECT LAST_INSERT_ID();";

            return await _defaultConnection.QuerySingleAsync<int>(sql, conductor, transaction: _defaultTransaction);
        }

        // traccar_sync vuelve a 0: solo pasa a 1 cuando Traccar confirma el cambio.
        public async Task<int> Update(int id, ConductorTelemetriaRequest conductor)
        {
            const string sql = @"UPDATE conductor_telemetria
                                 SET codusuario = @Codusuario,
                                     codigo_ibutton = @CodigoIbutton,
                                     nombres = @Nombres,
                                     apellidos = @Apellidos,
                                     dni = @Dni,
                                     telefono = @Telefono,
                                     estado = @Estado,
                                     traccar_sync = 0
                                 WHERE id = @Id";

            var parametros = new DynamicParameters(conductor);
            parametros.Add("Id", id);

            return await _defaultConnection.ExecuteAsync(sql, parametros, transaction: _defaultTransaction);
        }

        public async Task<int> Delete(int id)
        {
            const string sql = "DELETE FROM conductor_telemetria WHERE id = @Id";

            return await _defaultConnection.ExecuteAsync(sql, new { Id = id }, transaction: _defaultTransaction);
        }

        public async Task<int> ActualizarEstadoTraccar(int id, int? traccarDriverId, bool traccarSync)
        {
            const string sql = @"UPDATE conductor_telemetria
                                 SET traccar_driver_id = @TraccarDriverId, traccar_sync = @TraccarSync
                                 WHERE id = @Id";

            return await _defaultConnection.ExecuteAsync(
                sql,
                new { Id = id, TraccarDriverId = traccarDriverId, TraccarSync = traccarSync },
                transaction: _defaultTransaction);
        }
    }
}
