using Microsoft.Extensions.Configuration;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    public class TraccarReporteException : Exception
    {
        public TraccarReporteException(string mensaje, Exception? interna = null) : base(mensaje, interna) { }
    }

    public interface ITraccarReportesService
    {
        Task<List<TraccarEquipo>> GetEquiposAsync(CancellationToken ct = default);

        Task<List<TraccarResumen>> GetResumenAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default);

        Task<List<TraccarViaje>> GetViajesAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default);

        Task<List<TraccarParada>> GetParadasAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default);

        Task<List<TraccarEvento>> GetEventosAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default);

        // Posiciones por id (de ahí se toma la velocidad de cada evento).
        Task<List<TraccarPosicion>> GetPosicionesAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default);
    }

    // Lectura de equipos y reportes de Traccar con Basic Auth (sección "Traccar" de appsettings).
    // A diferencia de TraccarService, aquí cualquier fallo lanza TraccarReporteException: un reporte
    // incompleto no debe guardarse como si el día no hubiera tenido actividad.
    public class TraccarReportesService : ITraccarReportesService
    {
        // Equipos por llamada, para no armar URLs enormes ni cargar demasiado a Traccar de una vez.
        public const int EquiposPorLlamada = 20;
        public const int PosicionesPorLlamada = 100;

        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

        private readonly IConfiguration _configuration;
        private readonly HttpClient _httpClient;

        public TraccarReportesService(IConfiguration configuration, HttpClient httpClient)
        {
            _configuration = configuration;
            _httpClient = httpClient;
        }

        public Task<List<TraccarEquipo>> GetEquiposAsync(CancellationToken ct = default) =>
            GetListaAsync<TraccarEquipo>("api/devices", ct);

        public Task<List<TraccarResumen>> GetResumenAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default) =>
            GetReporteAsync<TraccarResumen>("summary", equipos, desde, hasta, "", ct);

        public Task<List<TraccarViaje>> GetViajesAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default) =>
            GetReporteAsync<TraccarViaje>("trips", equipos, desde, hasta, "", ct);

        public Task<List<TraccarParada>> GetParadasAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default) =>
            GetReporteAsync<TraccarParada>("stops", equipos, desde, hasta, "", ct);

        public Task<List<TraccarEvento>> GetEventosAsync(IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default) =>
            GetReporteAsync<TraccarEvento>("events", equipos, desde, hasta, "&type=alarm&type=deviceOverspeed", ct);

        public async Task<List<TraccarPosicion>> GetPosicionesAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default)
        {
            var resultado = new List<TraccarPosicion>();

            foreach (var lote in ids.Distinct().Chunk(PosicionesPorLlamada))
            {
                string parametros = string.Join("&", lote.Select(id => $"id={id}"));
                resultado.AddRange(await GetListaAsync<TraccarPosicion>($"api/positions?{parametros}", ct));
            }

            return resultado;
        }

        private async Task<List<T>> GetReporteAsync<T>(
            string reporte, IReadOnlyCollection<int> equipos, DateTimeOffset desde, DateTimeOffset hasta,
            string extra, CancellationToken ct)
        {
            var resultado = new List<T>();

            // Sin deviceId Traccar no filtra nada útil, así que con la lista vacía no se llama.
            foreach (var lote in equipos.Chunk(EquiposPorLlamada))
            {
                string ids = string.Join("&", lote.Select(id => $"deviceId={id}"));
                string ruta = $"api/reports/{reporte}?{ids}&from={FechaUtc(desde)}&to={FechaUtc(hasta)}{extra}";

                resultado.AddRange(await GetListaAsync<T>(ruta, ct));
            }

            return resultado;
        }

        private async Task<List<T>> GetListaAsync<T>(string ruta, CancellationToken ct)
        {
            string? url = _configuration["Traccar:Url"];
            string? usuario = _configuration["Traccar:User"];
            string? clave = _configuration["Traccar:Password"];

            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(clave))
            {
                throw new TraccarReporteException("Falta configurar Traccar:Url, Traccar:User o Traccar:Password en appsettings.json.");
            }

            // La ruta sin parámetros basta para identificar la llamada en los mensajes.
            string nombre = ruta.Split('?')[0];

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{url.TrimEnd('/')}/{ruta}");

                string credenciales = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{usuario}:{clave}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credenciales);

                // Sin este header los reportes de Traccar responden un archivo Excel.
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                using var response = await _httpClient.SendAsync(request, ct);

                if (!response.IsSuccessStatusCode)
                {
                    throw new TraccarReporteException($"Traccar respondió HTTP {(int)response.StatusCode} en {nombre}.");
                }

                await using var cuerpo = await response.Content.ReadAsStreamAsync(ct);

                return await JsonSerializer.DeserializeAsync<List<T>>(cuerpo, Json, ct) ?? new List<T>();
            }
            catch (TraccarReporteException)
            {
                throw;
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new TraccarReporteException($"Traccar no respondió a tiempo en {nombre}.", ex);
            }
            catch (JsonException ex)
            {
                throw new TraccarReporteException($"Traccar devolvió una respuesta que no se pudo leer en {nombre}.", ex);
            }
            catch (HttpRequestException ex)
            {
                throw new TraccarReporteException($"No se pudo comunicar con Traccar en {nombre}.", ex);
            }
        }

        private static string FechaUtc(DateTimeOffset fecha) =>
            fecha.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
