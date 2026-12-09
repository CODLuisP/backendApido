using VelsatBackendAPI.Data.Services;

namespace VelsatBackendAPI.Services
{
    // Recalcula el resumen de conducción eficiente cada MinutosRecalculo minutos (por defecto 15) y cierra
    // los días pasados. Solo corre si ConduccionEficiente:ProcesoActivo = true (apagado por defecto).
    public class ConduccionResumenHostedService : BackgroundService
    {
        private static readonly TimeSpan EsperaInicial = TimeSpan.FromMinutes(1);

        private readonly IConduccionResumenService _servicio;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ConduccionResumenHostedService> _logger;

        public ConduccionResumenHostedService(
            IConduccionResumenService servicio, IConfiguration configuration, ILogger<ConduccionResumenHostedService> logger)
        {
            _servicio = servicio;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!ConduccionEficienteOpciones.Leer(_configuration).ProcesoActivo)
            {
                _logger.LogInformation("Conducción eficiente: proceso automático apagado (ConduccionEficiente:ProcesoActivo)");
                return;
            }

            try
            {
                await Task.Delay(EsperaInicial, stoppingToken);

                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        await _servicio.ProcesarPendientesAsync(stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Conducción eficiente: error en el proceso automático");
                    }

                    await Task.Delay(TimeSpan.FromMinutes(ConduccionEficienteOpciones.Leer(_configuration).MinutosRecalculo), stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Apagado normal de la aplicación.
            }
        }
    }
}
