using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    public record ResultadoDia(string Codusuario, DateTime Fecha, bool Exito, int Filas, string? Error);

    public interface IConduccionResumenService
    {
        // Recalcula un día de una cuenta. cerrar = true marca el día como cerrado (C); false lo deja parcial (P).
        Task<ResultadoDia> ProcesarDiaAsync(string codusuario, DateTime fecha, bool cerrar, CancellationToken ct = default);

        // Hoy (parcial) y los días anteriores de la ventana de Traccar que no estén cerrados.
        Task ProcesarPendientesAsync(CancellationToken ct = default);
    }

    // Lee Traccar, aplica las reglas del PDF (ConduccionResumenCalculador) y guarda el resultado en
    // conduccion_resumen_diario. Un solo proceso a la vez: el automático y el manual no se pisan.
    public class ConduccionResumenService : IConduccionResumenService
    {
        private static readonly TimeSpan OffsetPeru = TimeSpan.FromHours(-5);
        private static readonly SemaphoreSlim Candado = new(1, 1);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ITraccarReportesService _traccar;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ConduccionResumenService> _logger;

        public ConduccionResumenService(
            IServiceScopeFactory scopeFactory,
            ITraccarReportesService traccar,
            IConfiguration configuration,
            ILogger<ConduccionResumenService> logger)
        {
            _scopeFactory = scopeFactory;
            _traccar = traccar;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<ResultadoDia> ProcesarDiaAsync(string codusuario, DateTime fecha, bool cerrar, CancellationToken ct = default)
        {
            await Candado.WaitAsync(ct);
            try
            {
                return await ProcesarDiaSinCandadoAsync(codusuario, fecha.Date, cerrar, ct);
            }
            finally
            {
                Candado.Release();
            }
        }

        public async Task ProcesarPendientesAsync(CancellationToken ct = default)
        {
            var opciones = ConduccionEficienteOpciones.Leer(_configuration);
            DateTime ahora = PeriodosConduccion.AhoraPeru();
            DateTime hoy = ahora.Date;

            List<string> cuentas;
            using (var scope = _scopeFactory.CreateScope())
            {
                cuentas = await scope.ServiceProvider.GetRequiredService<IReadOnlyUnitOfWork>()
                    .ConduccionResumenRepository.GetCuentasConTelemetria();
            }

            foreach (var cuenta in cuentas)
            {
                ct.ThrowIfCancellationRequested();

                Dictionary<DateTime, ConduccionResumenControl> control;
                using (var scope = _scopeFactory.CreateScope())
                {
                    var lista = await scope.ServiceProvider.GetRequiredService<IReadOnlyUnitOfWork>()
                        .ConduccionResumenRepository.GetControl(cuenta, hoy.AddDays(-PeriodosConduccion.DiasDeRetrasoDepuracion), hoy);
                    control = lista.ToDictionary(c => c.Fecha.Date);
                }

                // Del más antiguo al de hoy: lo atrasado se recupera primero.
                for (int atras = PeriodosConduccion.DiasDeRetrasoDepuracion - 1; atras >= 0; atras--)
                {
                    DateTime dia = hoy.AddDays(-atras);
                    control.TryGetValue(dia, out var estado);

                    bool esHoy = atras == 0;
                    // Un día pasado se cierra recién pasada la hora de cierre, para que entren los datos que llegan tarde.
                    bool cerrar = !esHoy && ahora >= dia.AddDays(1).Add(opciones.HoraCierreTs);

                    if (!esHoy && estado?.Estado == "C") continue;
                    if (estado?.Estado == "E" && estado.Intentos >= ConduccionEficienteOpciones.MaxIntentos) continue;

                    var r = await ProcesarDiaAsync(cuenta, dia, cerrar, ct);
                    if (!r.Exito)
                    {
                        _logger.LogWarning("Conducción eficiente: {Cuenta} {Fecha:yyyy-MM-dd} falló: {Error}", cuenta, dia, r.Error);
                    }
                }
            }
        }

        private async Task<ResultadoDia> ProcesarDiaSinCandadoAsync(string codusuario, DateTime fecha, bool cerrar, CancellationToken ct)
        {
            try
            {
                var filas = await CalcularAsync(codusuario, fecha, ct);

                using var scope = _scopeFactory.CreateScope();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                await uow.ConduccionResumenRepository.ReemplazarDia(codusuario, fecha, filas);
                await uow.ConduccionResumenRepository.GuardarControl(codusuario, fecha, cerrar ? "C" : "P", null);
                uow.SaveChanges();

                _logger.LogInformation("Conducción eficiente: {Cuenta} {Fecha:yyyy-MM-dd} {Estado}, {Filas} filas",
                    codusuario, fecha, cerrar ? "cerrado" : "parcial", filas.Count);

                return new ResultadoDia(codusuario, fecha, true, filas.Count, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Conducción eficiente: error al procesar {Cuenta} {Fecha:yyyy-MM-dd}", codusuario, fecha);

                // Se conserva lo que ya hubiera guardado el día; solo se anota el error para reintentar.
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                    await uow.ConduccionResumenRepository.GuardarControl(codusuario, fecha, "E", ex.Message);
                    uow.SaveChanges();
                }
                catch (Exception ex2)
                {
                    _logger.LogError(ex2, "Conducción eficiente: no se pudo registrar el error en la tabla de control");
                }

                return new ResultadoDia(codusuario, fecha, false, 0, ex.Message);
            }
        }

        private async Task<List<ConduccionResumenFila>> CalcularAsync(string codusuario, DateTime fecha, CancellationToken ct)
        {
            if ((PeriodosConduccion.AhoraPeru().Date - fecha).TotalDays >= PeriodosConduccion.DiasDeRetrasoDepuracion)
            {
                throw new InvalidOperationException("Traccar solo conserva 7 días de historial; ese día ya no se puede calcular.");
            }

            List<string> placas;
            List<LecturaCan> lecturas;
            ConduccionConfig config;

            // Día de Lima: de 05:00:00Z a 04:59:59Z del día siguiente.
            var desde = new DateTimeOffset(fecha.Year, fecha.Month, fecha.Day, 0, 0, 0, OffsetPeru);
            var hasta = desde.AddDays(1).AddSeconds(-1);

            using (var scope = _scopeFactory.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<IReadOnlyUnitOfWork>().ConduccionResumenRepository;
                placas = await repo.GetPlacasConTelemetria(codusuario);
                config = await repo.GetConfig(codusuario) ?? new ConduccionConfig();
                lecturas = placas.Count == 0
                    ? new List<LecturaCan>()
                    : await repo.GetLecturasCan(codusuario, placas, desde.ToUnixTimeSeconds(), hasta.ToUnixTimeSeconds());
            }

            if (placas.Count == 0) return new List<ConduccionResumenFila>();

            // Placa (deviceID) = name en Traccar. Se ignoran mayúsculas y espacios sobrantes.
            var equipos = (await _traccar.GetEquiposAsync(ct))
                .GroupBy(e => Normalizar(e.Name)).ToDictionary(g => g.Key, g => g.First());

            var porPlaca = new Dictionary<string, TraccarEquipo>();
            foreach (var placa in placas)
            {
                if (equipos.TryGetValue(Normalizar(placa), out var eq)) porPlaca[placa] = eq;
                else _logger.LogWarning("Conducción eficiente: la placa {Placa} de {Cuenta} no existe como equipo en Traccar", placa, codusuario);
            }

            if (porPlaca.Count == 0) return new List<ConduccionResumenFila>();

            var ids = porPlaca.Values.Select(e => e.Id).ToList();

            var resumen = (await _traccar.GetResumenAsync(ids, desde, hasta, ct)).ToDictionary(r => r.DeviceId, r => r);
            var viajes = (await _traccar.GetViajesAsync(ids, desde, hasta, ct)).ToLookup(v => v.DeviceId);
            var paradas = (await _traccar.GetParadasAsync(ids, desde, hasta, ct)).ToLookup(p => p.DeviceId);
            var eventos = (await _traccar.GetEventosAsync(ids, desde, hasta, ct)).ToLookup(e => e.DeviceId);
            var lecturasPorPlaca = lecturas.ToLookup(c => Normalizar(c.Placa));

            // Velocidad de cada frenada/aceleración brusca: sale de la posición del evento en Traccar.
            var idsPosicion = eventos.SelectMany(g => g)
                .Where(e => e.Type == "alarm" && e.Attributes?.Alarm is "hardBraking" or "hardAcceleration" && e.PositionId != null)
                .Select(e => e.PositionId!.Value)
                .ToList();

            var velocidades = (await _traccar.GetPosicionesAsync(idsPosicion, ct))
                .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().Speed);

            var filas = new List<ConduccionResumenFila>();
            foreach (var (placa, eq) in porPlaca)
            {
                filas.AddRange(ConduccionResumenCalculador.Calcular(
                    codusuario, fecha, placa,
                    resumen.TryGetValue(eq.Id, out var r) ? r.Distance : null,
                    viajes[eq.Id].ToList(), paradas[eq.Id].ToList(), eventos[eq.Id].ToList(),
                    eq.Attributes?.SpeedLimit,
                    lecturasPorPlaca[Normalizar(placa)].OrderBy(c => c.Timestamp).ToList(),
                    velocidades, config));
            }

            return filas;
        }

        private static string Normalizar(string? texto) => (texto ?? "").Trim().ToUpperInvariant();
    }
}
