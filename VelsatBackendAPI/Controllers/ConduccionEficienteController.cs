using Microsoft.AspNetCore.Mvc;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Controllers
{
    // Pantalla "Conducción eficiente": vistas por vehículos y por conductores, leídas del resumen diario.
    [Route("api/[controller]")]
    [ApiController]
    public class ConduccionEficienteController : ControllerBase
    {
        private readonly IReadOnlyUnitOfWork _readOnlyUow;
        private readonly IConduccionResumenService _resumenService;
        private readonly IUnitOfWork _uow;

        public ConduccionEficienteController(
            IReadOnlyUnitOfWork readOnlyUow, IConduccionResumenService resumenService, IUnitOfWork uow)
        {
            _readOnlyUow = readOnlyUow;
            _resumenService = resumenService;
            _uow = uow;
        }

        // POST api/conduccioneficiente/recalcular?codusuario=movilbus&fecha=2026-12-08
        // Uso interno (pruebas y correcciones): vuelve a leer Traccar y rehace el resumen de ese día.
        // El día queda cerrado si ya terminó y parcial si es hoy. Solo admite los últimos 7 días.
        [HttpPost("recalcular")]
        public async Task<IActionResult> Recalcular([FromQuery] string codusuario, [FromQuery] string fecha, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(codusuario))
            {
                return BadRequest(new { mensaje = "El parámetro codusuario es requerido." });
            }

            if (!DateTime.TryParseExact(fecha, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var dia))
            {
                return BadRequest(new { mensaje = "La fecha debe tener el formato yyyy-MM-dd." });
            }

            DateTime hoy = PeriodosConduccion.AhoraPeru().Date;
            if (dia > hoy || (hoy - dia).TotalDays >= PeriodosConduccion.DiasDeRetrasoDepuracion)
            {
                return BadRequest(new { mensaje = "Solo se pueden recalcular los últimos 7 días, hasta hoy." });
            }

            var r = await _resumenService.ProcesarDiaAsync(codusuario, dia, cerrar: dia < hoy, ct);

            return r.Exito
                ? Ok(new { codusuario, fecha = dia.ToString("yyyy-MM-dd"), filas = r.Filas })
                : StatusCode(502, new { mensaje = r.Error });
        }

        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus
        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=ultimos_7_dias
        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=personalizado&desde=2026-12-01&hasta=2026-12-03
        //
        // "Clasificar por: Vehículos". periodo (por defecto "hoy"): hoy, ayer, esta_semana, ultima_semana,
        // ultimos_7_dias, ultimos_30_dias, este_mes, ultimo_mes, personalizado. Las fechas son hora de Perú.
        [HttpGet("vehiculos")]
        public async Task<IActionResult> GetVehiculos(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta)
        {
            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            try
            {
                var repo = _readOnlyUow.ConduccionEficienteRepository;
                var config = await GetConfigCuenta(cuenta!);

                var placas = await repo.GetPlacas(cuenta!);
                var acumulados = await repo.GetAcumulado(cuenta!, rango!.Desde, rango.Hasta);
                var registrados = await GetRegistrados(cuenta!, acumulados);

                return Ok(new ConduccionVehiculosResponse
                {
                    Periodo = rango,
                    UltimaActualizacion = ConduccionConsulta.UltimaActualizacion(acumulados),
                    Vehiculos = ConduccionConsulta.PorVehiculo(placas, acumulados, registrados, config)
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la conducción eficiente.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/conductores?codusuario=movilbus&periodo=ayer
        //
        // "Clasificar por: Conductores". Mismos parámetros que /vehiculos. Incluye una fila
        // "Ningún conductor" (sinConductor = true) con la actividad sin iButton.
        [HttpGet("conductores")]
        public async Task<IActionResult> GetConductores(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta)
        {
            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            try
            {
                var config = await GetConfigCuenta(cuenta!);

                var acumulados = await _readOnlyUow.ConduccionEficienteRepository.GetAcumulado(cuenta!, rango!.Desde, rango.Hasta);
                var registrados = await GetRegistrados(cuenta!, acumulados);

                return Ok(new ConduccionConductoresResponse
                {
                    Periodo = rango,
                    UltimaActualizacion = ConduccionConsulta.UltimaActualizacion(acumulados),
                    Conductores = ConduccionConsulta.PorConductor(acumulados, registrados, config)
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la conducción eficiente.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/configuracion?codusuario=movilbus
        // Puntos que descuenta cada evento por cada 100 km (se parte de 10) y km mínimos para puntuar.
        // Si la cuenta nunca la configuró, devuelve los valores por defecto.
        [HttpGet("configuracion")]
        public async Task<IActionResult> GetConfiguracion([FromQuery] string codusuario)
        {
            if (string.IsNullOrWhiteSpace(codusuario))
            {
                return BadRequest(new { mensaje = "El parámetro codusuario es requerido." });
            }

            try
            {
                return Ok(await GetConfigCuenta(codusuario.Trim()));
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la configuración.", error = ex.Message });
            }
        }

        // PUT api/conduccioneficiente/configuracion?codusuario=movilbus
        // Body: { "ptsFrenada": 1, "ptsAceleracion": 0.5, "ptsGiro": 0.75, "ptsExceso": 1, "velAltaKmh": 50, "rpmMax": 2500, "kmMinimo": 10 }
        // Reemplaza toda la configuración. El cambio se aplica también a los días pasados, porque los
        // puntos se calculan al consultar.
        [HttpPut("configuracion")]
        public async Task<IActionResult> PutConfiguracion([FromQuery] string codusuario, [FromBody] ConduccionConfig config)
        {
            if (string.IsNullOrWhiteSpace(codusuario))
            {
                return BadRequest(new { mensaje = "El parámetro codusuario es requerido." });
            }

            if (config == null)
            {
                return BadRequest(new { mensaje = "Falta el cuerpo con la configuración." });
            }

            var puntos = new[] { config.PtsFrenada, config.PtsAceleracion, config.PtsGiro, config.PtsExceso };
            if (puntos.Any(p => p < 0 || p > 10))
            {
                return BadRequest(new { mensaje = "Los puntos por evento deben estar entre 0 y 10." });
            }

            if (config.VelAltaKmh < 1 || config.VelAltaKmh > 250)
            {
                return BadRequest(new { mensaje = "La velocidad alta debe estar entre 1 y 250 km/h." });
            }

            if (config.RpmMax < 500 || config.RpmMax > 10000)
            {
                return BadRequest(new { mensaje = "Las RPM máximas deben estar entre 500 y 10000." });
            }

            if (config.KmMinimo < 0 || config.KmMinimo > 1000)
            {
                return BadRequest(new { mensaje = "Los km mínimos deben estar entre 0 y 1000." });
            }

            try
            {
                var cuenta = codusuario.Trim();
                await _uow.ConduccionResumenRepository.GuardarConfig(cuenta, config);
                _uow.SaveChanges();

                return Ok(config);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al guardar la configuración.", error = ex.Message });
            }
        }

        private async Task<ConduccionConfig> GetConfigCuenta(string codusuario) =>
            await _readOnlyUow.ConduccionResumenRepository.GetConfig(codusuario) ?? new ConduccionConfig();

        private async Task<Dictionary<string, ConductorRegistrado>> GetRegistrados(string codusuario, IEnumerable<ConduccionAcumulado> acumulados)
        {
            var codigos = acumulados.Select(a => a.CodigoIbutton).Where(c => c != "").Distinct().ToList();
            var lista = await _readOnlyUow.ConduccionEficienteRepository.GetConductores(codusuario, codigos);
            return lista.ToDictionary(c => c.CodigoIbutton, StringComparer.OrdinalIgnoreCase);
        }

        // Valida cuenta y período; devuelve la respuesta de error lista o el rango resuelto.
        private (string? Cuenta, PeriodoConduccion? Rango, IActionResult? Error) Validar(
            string? codusuario, string? periodo, string? desde, string? hasta)
        {
            if (string.IsNullOrWhiteSpace(codusuario))
            {
                return (null, null, BadRequest(new { mensaje = "El parámetro codusuario es requerido." }));
            }

            DateTime? desdeFecha = null, hastaFecha = null;

            if (!string.IsNullOrWhiteSpace(desde))
            {
                if (!PeriodosConduccion.TryParseFecha(desde, out var d))
                {
                    return (null, null, BadRequest(new { mensaje = "El parámetro desde no es una fecha válida (ej. 2026-12-01)." }));
                }
                desdeFecha = d;
            }

            if (!string.IsNullOrWhiteSpace(hasta))
            {
                if (!PeriodosConduccion.TryParseFecha(hasta, out var h))
                {
                    return (null, null, BadRequest(new { mensaje = "El parámetro hasta no es una fecha válida (ej. 2026-12-03)." }));
                }
                hastaFecha = h;
            }

            var (rango, error) = PeriodosConduccion.Resolver(periodo, desdeFecha, hastaFecha, PeriodosConduccion.AhoraPeru());

            if (rango == null)
            {
                return (null, null, BadRequest(new { mensaje = error }));
            }

            if ((rango.Hasta.Date - rango.Desde.Date).TotalDays + 1 > PeriodosConduccion.MaxDiasConsulta)
            {
                return (null, null, BadRequest(new { mensaje = $"El rango no puede superar {PeriodosConduccion.MaxDiasConsulta} días." }));
            }

            return (codusuario.Trim(), rango, null);
        }
    }
}
