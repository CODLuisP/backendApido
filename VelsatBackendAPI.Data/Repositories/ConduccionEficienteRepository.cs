using Dapper;
using System.Data;
using System.Text.RegularExpressions;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // Solo lectura. DefaultConnection (esquema gts): device, eventdata, historicos y conductor_telemetria.
    // SecondConnection: las tablas depuradas que lista historicos.
    public class ConduccionEficienteRepository : IConduccionEficienteRepository
    {
        private static readonly Regex NombreTabla = new("^[A-Za-z0-9_.]+$", RegexOptions.Compiled);

        private readonly IDbConnection _defaultConnection;
        private readonly IDbConnection _secondConnection;
        private readonly IDbTransaction? _defaultTransaction;
        private readonly IDbTransaction? _secondTransaction;

        public ConduccionEficienteRepository(
            IDbConnection defaultConnection,
            IDbConnection secondConnection,
            IDbTransaction? defaultTransaction,
            IDbTransaction? secondTransaction)
        {
            _defaultConnection = defaultConnection;
            _secondConnection = secondConnection;
            _defaultTransaction = defaultTransaction;
            _secondTransaction = secondTransaction;
        }

        public async Task<List<ConduccionVehiculo>> GetVehiculosConConductores(string codusuario, long desdeUnix, long hastaUnix)
        {
            const string sqlVehiculos = @"SELECT deviceID FROM device
                                          WHERE accountID = @Codusuario AND telemetria = 1
                                          ORDER BY deviceID";

            var placas = (await _defaultConnection.QueryAsync<string>(
                sqlVehiculos, new { Codusuario = codusuario }, transaction: _defaultTransaction)).ToList();

            if (placas.Count == 0)
            {
                return new List<ConduccionVehiculo>();
            }

            // Siempre se consulta eventdata para todo el rango (la depuración puede atrasarse). Si el rango
            // toca la zona depurada, se complementa con las tablas de historicos; un registro que aparezca
            // en ambos lados no duplica nada porque después se combina por (placa, conductor).
            var filas = await ConsultarFilas(
                _defaultConnection, _defaultTransaction, "eventdata", codusuario, placas, desdeUnix, hastaUnix);

            long finHistoricos = PeriodosConduccion.FinHistoricos(PeriodosConduccion.AhoraPeru());

            if (desdeUnix <= finHistoricos)
            {
                long hastaHistoricos = Math.Min(hastaUnix, finHistoricos);

                const string sqlTablas = "SELECT tabla FROM historicos WHERE timeini <= @HastaUnix AND timefin >= @DesdeUnix";

                var tablas = (await _defaultConnection.QueryAsync<Historicos>(
                    sqlTablas, new { DesdeUnix = desdeUnix, HastaUnix = hastaHistoricos }, transaction: _defaultTransaction)).ToList();

                foreach (var tabla in tablas)
                {
                    // El nombre sale de la base de datos, pero se valida porque va dentro del SQL.
                    if (!NombreTabla.IsMatch(tabla.Tabla))
                    {
                        throw new InvalidOperationException($"Nombre de tabla histórica no válido: {tabla.Tabla}");
                    }

                    filas.AddRange(await ConsultarFilas(
                        _secondConnection, _secondTransaction, tabla.Tabla, codusuario, placas, desdeUnix, hastaHistoricos));
                }

                filas = filas
                    .GroupBy(f => (f.Placa, Codigo: f.CodigoIbutton ?? ""))
                    .Select(g => new FilaConductor
                    {
                        Placa = g.Key.Placa,
                        CodigoIbutton = g.First().CodigoIbutton,
                        PrimerRegistro = g.Min(x => x.PrimerRegistro)
                    })
                    .ToList();
            }

            var codigos = filas
                .Where(f => !EsSinConductor(f.CodigoIbutton))
                .Select(f => f.CodigoIbutton!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var registrados = new Dictionary<string, ConductorRegistrado>(StringComparer.OrdinalIgnoreCase);

            if (codigos.Count > 0)
            {
                const string sqlRegistrados = @"SELECT id AS Id, codigo_ibutton AS CodigoIbutton, nombres AS Nombres, apellidos AS Apellidos
                                                FROM conductor_telemetria
                                                WHERE codusuario = @Codusuario AND codigo_ibutton IN @Codigos";

                var lista = await _defaultConnection.QueryAsync<ConductorRegistrado>(
                    sqlRegistrados, new { Codusuario = codusuario, Codigos = codigos }, transaction: _defaultTransaction);

                foreach (var c in lista)
                {
                    registrados[c.CodigoIbutton] = c;
                }
            }

            var porPlaca = filas.ToLookup(f => f.Placa);

            return placas.Select(placa =>
            {
                var delVehiculo = porPlaca[placa].ToList();

                var conductores = delVehiculo
                    .Where(f => !EsSinConductor(f.CodigoIbutton))
                    .OrderBy(f => f.PrimerRegistro)
                    .Select(f => registrados.TryGetValue(f.CodigoIbutton!, out var c)
                        ? new ConduccionConductor
                        {
                            Id = c.Id,
                            CodigoIbutton = c.CodigoIbutton,
                            Nombre = $"{c.Nombres} {c.Apellidos}".Trim(),
                            Registrado = true
                        }
                        : new ConduccionConductor { CodigoIbutton = f.CodigoIbutton!, Registrado = false })
                    .ToList();

                return new ConduccionVehiculo
                {
                    Placa = placa,
                    Conductores = conductores,
                    // Sin ningún registro en el período también se muestra como "Ningún conductor".
                    SinConductor = delVehiculo.Count == 0 || delVehiculo.Any(f => EsSinConductor(f.CodigoIbutton))
                };
            }).ToList();
        }

        // El conductor viaja en cada registro (attributes.driverUniqueId); sin llave no existe la clave.
        // IN sobre deviceID mantiene la búsqueda sobre la clave (accountID, deviceID, timestamp).
        private static async Task<List<FilaConductor>> ConsultarFilas(
            IDbConnection conexion, IDbTransaction? transaccion, string tabla,
            string codusuario, List<string> placas, long desdeUnix, long hastaUnix)
        {
            string sql = $@"SELECT deviceID AS Placa,
                                   JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.driverUniqueId')) AS CodigoIbutton,
                                   MIN(timestamp) AS PrimerRegistro
                            FROM {tabla}
                            WHERE accountID = @Codusuario
                              AND deviceID IN @Placas
                              AND timestamp BETWEEN @DesdeUnix AND @HastaUnix
                            GROUP BY deviceID, JSON_UNQUOTE(JSON_EXTRACT(attributes, '$.driverUniqueId'))";

            var filas = await conexion.QueryAsync<FilaConductor>(
                sql,
                new { Codusuario = codusuario, Placas = placas, DesdeUnix = desdeUnix, HastaUnix = hastaUnix },
                transaction: transaccion);

            return filas.ToList();
        }

        // Traccar no escribe la clave sin llave; el equipo puede mandar 0 al soltarla.
        private static bool EsSinConductor(string? codigo) =>
            string.IsNullOrWhiteSpace(codigo) || codigo.Trim('0').Length == 0;

        private class FilaConductor
        {
            public string Placa { get; set; } = "";
            public string? CodigoIbutton { get; set; }
            public long PrimerRegistro { get; set; }
        }

        private class ConductorRegistrado
        {
            public int Id { get; set; }
            public string CodigoIbutton { get; set; } = "";
            public string? Nombres { get; set; }
            public string? Apellidos { get; set; }
        }
    }
}
