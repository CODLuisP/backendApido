using Microsoft.AspNetCore.Mvc;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Controllers
{
    // Pantalla "Conducción eficiente". Por ahora solo la vista por vehículos: placa y conductores.
    [Route("api/[controller]")]
    [ApiController]
    public class ConduccionEficienteController : ControllerBase
    {
        private readonly IReadOnlyUnitOfWork _readOnlyUow;
        private readonly IConduccionResumenService _resumenService;

        public ConduccionEficienteController(IReadOnlyUnitOfWork readOnlyUow, IConduccionResumenService resumenService)
        {
            _readOnlyUow = readOnlyUow;
            _resumenService = resumenService;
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
        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=personalizado&desde=2026-12-01T00:00&hasta=2026-12-03T23:59
        //
        // periodo (por defecto "hoy"): hoy, ayer, esta_semana, ultima_semana, ultimos_7_dias,
        // ultimos_30_dias, este_mes, ultimo_mes, personalizado. Las fechas son hora de Perú.
        [HttpGet("vehiculos")]
        public async Task<IActionResult> GetVehiculos(
            [FromQuery] string codusuario,
            [FromQuery] string? periodo,
            [FromQuery] string? desde,
            [FromQuery] string? hasta)
        {
            if (string.IsNullOrWhiteSpace(codusuario))
            {
                return BadRequest(new { mensaje = "El parámetro codusuario es requerido." });
            }

            DateTime? desdeFecha = null, hastaFecha = null;

            if (!string.IsNullOrWhiteSpace(desde))
            {
                if (!PeriodosConduccion.TryParseFecha(desde, out var d))
                {
                    return BadRequest(new { mensaje = "El parámetro desde no es una fecha válida (ej. 2026-12-01T00:00)." });
                }
                desdeFecha = d;
            }

            if (!string.IsNullOrWhiteSpace(hasta))
            {
                if (!PeriodosConduccion.TryParseFecha(hasta, out var h))
                {
                    return BadRequest(new { mensaje = "El parámetro hasta no es una fecha válida (ej. 2026-12-03T23:59)." });
                }
                hastaFecha = h;
            }

            DateTime ahoraPeru = PeriodosConduccion.AhoraPeru();
            var (rango, error) = PeriodosConduccion.Resolver(periodo, desdeFecha, hastaFecha, ahoraPeru);

            if (rango == null)
            {
                return BadRequest(new { mensaje = error });
            }

            if ((rango.Hasta - rango.Desde).TotalDays > PeriodosConduccion.MaxDiasConsulta)
            {
                return BadRequest(new { mensaje = $"El rango no puede superar {PeriodosConduccion.MaxDiasConsulta} días." });
            }

            try
            {
                var vehiculos = await _readOnlyUow.ConduccionEficienteRepository
                    .GetVehiculosConConductores(codusuario.Trim(), rango.DesdeUnix, rango.HastaUnix);

                return Ok(new ConduccionVehiculosResponse { Periodo = rango, Vehiculos = vehiculos });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la conducción eficiente.", error = ex.Message });
            }
        }
    }
}
