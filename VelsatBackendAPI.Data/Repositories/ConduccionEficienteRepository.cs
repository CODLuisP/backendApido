using Dapper;
using System.Data;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // Solo lectura, DefaultConnection (esquema gts): device, conduccion_resumen_diario y conductor_telemetria.
    public class ConduccionEficienteRepository : IConduccionEficienteRepository
    {
        private readonly IDbConnection _connection;
        private readonly IDbTransaction? _transaction;

        public ConduccionEficienteRepository(IDbConnection connection, IDbTransaction? transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        public async Task<List<string>> GetPlacas(string codusuario) =>
            (await _connection.QueryAsync<string>(
                "SELECT deviceID FROM device WHERE accountID = @Codusuario AND telemetria = 1 ORDER BY deviceID",
                new { Codusuario = codusuario }, transaction: _transaction)).ToList();

        public async Task<List<ConduccionAcumulado>> GetAcumulado(string codusuario, DateTime desde, DateTime hasta)
        {
            // Solo vehículos que hoy tienen telemetría. Los litros pueden ser NULL (sin dato del CAN):
            // por eso se suman aparte los km de esos días, para que el consumo no se diluya.
            const string sql = @"SELECT r.placa AS Placa, r.codigo_ibutton AS CodigoIbutton,
                                        SUM(r.km) AS Km,
                                        SUM(CASE WHEN r.litros IS NOT NULL THEN r.km ELSE 0 END) AS KmConLitros,
                                        COALESCE(SUM(r.litros), 0) AS Litros,
                                        CAST(SUM(r.seg_conduccion) AS SIGNED) AS SegConduccion,
                                        CAST(SUM(r.frenadas) AS SIGNED) AS Frenadas,
                                        CAST(SUM(r.frenadas_alta) AS SIGNED) AS FrenadasAlta,
                                        CAST(SUM(r.aceleraciones) AS SIGNED) AS Aceleraciones,
                                        CAST(SUM(r.aceleraciones_alta) AS SIGNED) AS AceleracionesAlta,
                                        CAST(SUM(r.giros) AS SIGNED) AS Giros,
                                        CAST(SUM(r.excesos) AS SIGNED) AS Excesos,
                                        CAST(SUM(r.seg_ralenti) AS SIGNED) AS SegRalenti,
                                        CAST(SUM(r.seg_rpm_exceso) AS SIGNED) AS SegRpmExceso,
                                        MAX(r.updated_at) AS Actualizado
                                 FROM conduccion_resumen_diario r
                                 WHERE r.codusuario = @Codusuario
                                   AND r.fecha BETWEEN @Desde AND @Hasta
                                   AND r.placa IN (SELECT deviceID FROM device WHERE accountID = @Codusuario AND telemetria = 1)
                                 GROUP BY r.placa, r.codigo_ibutton";

            return (await _connection.QueryAsync<ConduccionAcumulado>(sql,
                new { Codusuario = codusuario, Desde = desde.Date, Hasta = hasta.Date },
                transaction: _transaction)).ToList();
        }

        public async Task<List<ConductorRegistrado>> GetConductores(string codusuario, IReadOnlyCollection<string> codigos)
        {
            if (codigos.Count == 0) return new List<ConductorRegistrado>();

            const string sql = @"SELECT id AS Id, codigo_ibutton AS CodigoIbutton, nombres AS Nombres, apellidos AS Apellidos
                                 FROM conductor_telemetria
                                 WHERE codusuario = @Codusuario AND codigo_ibutton IN @Codigos";

            return (await _connection.QueryAsync<ConductorRegistrado>(sql,
                new { Codusuario = codusuario, Codigos = codigos }, transaction: _transaction)).ToList();
        }
    }
}
