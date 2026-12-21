using Microsoft.Extensions.Logging;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    public record ConduccionCalculo(
        List<string> Placas,
        List<ConduccionAcumulado> Acumulados,
        Dictionary<string, ConductorRegistrado> Registrados,
        ConduccionConfig Config,
        List<EventoConduccion> Eventos);

    public interface IConduccionEficienteService
    {
        // Calcula en el momento los totales por (placa, conductor) del rango pedido.
        // placas: filtro opcional; null o vacío = todas las unidades con telemetría de la cuenta.
        Task<ConduccionCalculo> CalcularAsync(
            string codusuario, PeriodoConduccion periodo, IReadOnlyCollection<string>? placas, CancellationToken ct = default,
            bool porDia = false);
    }

    // Eventos (frenadas, aceleraciones, giros, excesos) desde la API de Traccar; todo lo demás desde
    // eventdata y, para días depurados, desde las tablas de historicos.
    public class ConduccionEficienteService : IConduccionEficienteService
    {
        private static readonly TimeSpan OffsetPeru = TimeSpan.FromHours(-5);

        private readonly IReadOnlyUnitOfWork _uow;
        private readonly ITraccarReportesService _traccar;
        private readonly ILogger<ConduccionEficienteService> _logger;

        public ConduccionEficienteService(IReadOnlyUnitOfWork uow, ITraccarReportesService traccar, ILogger<ConduccionEficienteService> logger)
        {
            _uow = uow;
            _traccar = traccar;
            _logger = logger;
        }

        public async Task<ConduccionCalculo> CalcularAsync(
            string codusuario, PeriodoConduccion periodo, IReadOnlyCollection<string>? placas, CancellationToken ct = default,
            bool porDia = false)
        {
            var repo = _uow.ConduccionEficienteRepository;
            var config = await repo.GetConfig(codusuario) ?? new ConduccionConfig();

            var todas = await repo.GetPlacas(codusuario);
            var filtro = placas is { Count: > 0 }
                ? new HashSet<string>(placas.Select(Normalizar))
                : null;
            var elegidas = filtro == null ? todas : todas.Where(p => filtro.Contains(Normalizar(p))).ToList();

            if (elegidas.Count == 0)
            {
                return new ConduccionCalculo(elegidas, new(), new(StringComparer.OrdinalIgnoreCase), config, new());
            }

            var registros = await repo.GetRegistros(codusuario, elegidas, periodo.DesdeUnix, periodo.HastaUnix);

            // Placa (deviceID) = name en Traccar. Se ignoran mayúsculas y espacios sobrantes.
            var equipos = (await _traccar.GetEquiposAsync(ct))
                .GroupBy(e => Normalizar(e.Name)).ToDictionary(g => g.Key, g => g.First());

            var porPlaca = new Dictionary<string, TraccarEquipo>();
            foreach (var placa in elegidas)
            {
                if (equipos.TryGetValue(Normalizar(placa), out var eq)) porPlaca[placa] = eq;
                else _logger.LogWarning("Conducción eficiente: la placa {Placa} de {Cuenta} no existe como equipo en Traccar", placa, codusuario);
            }

            var desde = new DateTimeOffset(DateTime.SpecifyKind(periodo.Desde, DateTimeKind.Unspecified), OffsetPeru);
            var hasta = new DateTimeOffset(DateTime.SpecifyKind(periodo.Hasta, DateTimeKind.Unspecified), OffsetPeru);

            var eventos = porPlaca.Count == 0
                ? Enumerable.Empty<TraccarEvento>().ToLookup(e => e.DeviceId)
                : (await _traccar.GetEventosAsync(porPlaca.Values.Select(e => e.Id).ToList(), desde, hasta, ct)).ToLookup(e => e.DeviceId);

            var registrosPorPlaca = registros.ToLookup(r => Normalizar(r.Placa));
            var acumulados = new List<ConduccionAcumulado>();
            var eventosConduccion = new List<EventoConduccion>();

            foreach (var placa in elegidas)
            {
                porPlaca.TryGetValue(placa, out var eq);

                acumulados.AddRange(ConduccionCalculador.Calcular(
                    placa,
                    registrosPorPlaca[Normalizar(placa)].ToList(),
                    eq == null ? new List<TraccarEvento>() : eventos[eq.Id].ToList(),
                    eq?.Attributes?.SpeedLimit,
                    config,
                    eventosConduccion,
                    porDia));
            }

            var codigos = acumulados.Select(a => a.CodigoIbutton).Where(c => c != "").Distinct().ToList();
            var registrados = (await repo.GetConductores(codusuario, codigos))
                .ToDictionary(c => c.CodigoIbutton, StringComparer.OrdinalIgnoreCase);

            return new ConduccionCalculo(elegidas, acumulados, registrados, config,
                eventosConduccion.OrderBy(e => e.HoraUnix).ToList());
        }

        private static string Normalizar(string? texto) => (texto ?? "").Trim().ToUpperInvariant();
    }
}
