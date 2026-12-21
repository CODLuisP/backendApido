using Microsoft.AspNetCore.Mvc;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Controllers
{
    // Pantalla "Conducción eficiente": vistas por vehículos y por conductores, calculadas en el momento
    // (eventos de Traccar + eventdata / tablas depuradas), y configuración del puntaje por cuenta.
    [Route("api/[controller]")]
    [ApiController]
    public class ConduccionEficienteController : ControllerBase
    {
        private readonly IReadOnlyUnitOfWork _readOnlyUow;
        private readonly IUnitOfWork _uow;
        private readonly IConduccionEficienteService _servicio;

        public ConduccionEficienteController(IReadOnlyUnitOfWork readOnlyUow, IUnitOfWork uow, IConduccionEficienteService servicio)
        {
            _readOnlyUow = readOnlyUow;
            _uow = uow;
            _servicio = servicio;
        }

        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus
        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=ultimos_7_dias
        // GET api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=personalizado&desde=2026-12-08T02:00&hasta=2026-12-10T23:59
        //
        // "Clasificar por: Vehículos". periodo (por defecto "hoy"): hoy, ayer, esta_semana, ultima_semana,
        // ultimos_7_dias, ultimos_30_dias, este_mes, ultimo_mes, personalizado. Fechas en hora de Perú.
        // placas (opcional): lista separada por comas para ver solo esas unidades.
        [HttpGet("vehiculos")]
        public async Task<IActionResult> GetVehiculos(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta,
            [FromQuery] string? placas, CancellationToken ct)
        {
            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            try
            {
                var calculo = await _servicio.CalcularAsync(cuenta!, rango!, Lista(placas), ct);

                return Ok(new ConduccionVehiculosResponse
                {
                    Periodo = rango!,
                    Vehiculos = ConduccionConsulta.PorVehiculo(calculo.Placas, calculo.Acumulados, calculo.Registrados, calculo.Config)
                });
            }
            catch (TraccarReporteException ex)
            {
                return StatusCode(502, new { mensaje = "No se pudieron obtener los eventos de Traccar.", error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la conducción eficiente.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/conductores?codusuario=movilbus&periodo=ayer
        //
        // "Clasificar por: Conductores". Mismos parámetros que /vehiculos, más conductores (opcional):
        // códigos iButton separados por comas para ver solo esos conductores ("ninguno" = fila sin conductor).
        // Incluye una fila "Ningún conductor" (sinConductor = true) con la actividad sin iButton.
        [HttpGet("conductores")]
        public async Task<IActionResult> GetConductores(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta,
            [FromQuery] string? placas, [FromQuery] string? conductores, CancellationToken ct)
        {
            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            try
            {
                var calculo = await _servicio.CalcularAsync(cuenta!, rango!, Lista(placas), ct);
                var lista = ConduccionConsulta.PorConductor(calculo.Acumulados, calculo.Registrados, calculo.Config);

                var filtro = Lista(conductores);
                if (filtro != null)
                {
                    var codigos = new HashSet<string>(filtro.Select(c => c.Equals("ninguno", StringComparison.OrdinalIgnoreCase) ? "" : c),
                        StringComparer.OrdinalIgnoreCase);
                    lista = lista.Where(c => codigos.Contains(c.CodigoIbutton)).ToList();
                }

                return Ok(new ConduccionConductoresResponse { Periodo = rango!, Conductores = lista });
            }
            catch (TraccarReporteException ex)
            {
                return StatusCode(502, new { mensaje = "No se pudieron obtener los eventos de Traccar.", error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la conducción eficiente.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/eventos?codusuario=movilbus&periodo=ultimos_7_dias&placas=2159&conductores=42706803
        //
        // Los eventos que forman el puntaje (frenadas, aceleraciones, giros, excesos de velocidad y otras
        // alarmas), uno por uno, con la hora y las coordenadas donde ocurrieron, para dibujarlos en el mapa.
        // Mismos parámetros de período y filtros que /vehiculos y /conductores, más:
        //   tipos (opcional): frenada, aceleracion, giro, exceso, alarma, separados por comas.
        // conductores: códigos iButton ("ninguno" = eventos sin conductor). Cada evento trae su conductor.
        [HttpGet("eventos")]
        public async Task<IActionResult> GetEventos(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta,
            [FromQuery] string? placas, [FromQuery] string? conductores, [FromQuery] string? tipos, CancellationToken ct)
        {
            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            var tiposValidos = new HashSet<string> { "frenada", "aceleracion", "giro", "exceso", "alarma" };
            var tiposFiltro = Lista(tipos)?.Select(t => t.ToLowerInvariant()).ToHashSet();
            if (tiposFiltro != null && !tiposFiltro.IsSubsetOf(tiposValidos))
            {
                return BadRequest(new { mensaje = "tipos solo admite: frenada, aceleracion, giro, exceso, alarma." });
            }

            var codigosFiltro = Lista(conductores)?
                .Select(c => c.Equals("ninguno", StringComparison.OrdinalIgnoreCase) ? "" : c.ToUpperInvariant())
                .ToHashSet();

            try
            {
                var calculo = await _servicio.CalcularAsync(cuenta!, rango!, Lista(placas), ct);
                var eventos = ConduccionConsulta.Eventos(calculo.Eventos, calculo.Registrados, codigosFiltro, tiposFiltro);

                return Ok(new ConduccionEventosResponse
                {
                    Periodo = rango!,
                    Total = eventos.Count,
                    SinUbicacion = eventos.Count(e => e.Latitud == null || e.Longitud == null),
                    Eventos = eventos
                });
            }
            catch (TraccarReporteException ex)
            {
                return StatusCode(502, new { mensaje = "No se pudieron obtener los eventos de Traccar.", error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener los eventos.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/serie-diaria?codusuario=movilbus&periodo=ultimos_7_dias
        //
        // Totales de la flota por día, para el gráfico de tendencia del Resumen. Requiere token.
        [HttpGet("serie-diaria")]
        [TokenCuenta]
        public async Task<IActionResult> GetSerieDiaria(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta,
            [FromQuery] string? placas, CancellationToken ct)
        {
            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            try
            {
                var filtro = Lista(placas);
                if (filtro != null)
                {
                    var propias = await _readOnlyUow.ConduccionEficienteRepository.GetPlacas(cuenta!);
                    var ajena = filtro.FirstOrDefault(p => !propias.Contains(p, StringComparer.OrdinalIgnoreCase));
                    if (ajena != null) return BadRequest(new { mensaje = $"La placa {ajena} no es de la cuenta." });
                }

                var calculo = await _servicio.CalcularAsync(cuenta!, rango!, filtro, ct, porDia: true);

                return Ok(new ConduccionSerieResponse
                {
                    Periodo = rango!,
                    Dias = ConduccionConsulta.SerieDiaria(rango!, calculo.Acumulados, calculo.Config, PeriodosConduccion.AhoraPeru())
                });
            }
            catch (TraccarReporteException ex)
            {
                return StatusCode(502, new { mensaje = "No se pudieron obtener los eventos de Traccar.", error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la serie diaria.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/excel?codusuario=movilbus&clasificarPor=vehiculos&vista=detallada&periodo=ayer
        //
        // Descarga el Excel de la pantalla. Mismos parámetros de período y filtros que /vehiculos y /conductores, más:
        //   clasificarPor: vehiculos (por defecto) | conductores
        //   vista: simplificada (por defecto) | detallada
        // conductores solo aplica con clasificarPor=conductores.
        [HttpGet("excel")]
        public async Task<IActionResult> DescargarExcel(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta,
            [FromQuery] string? placas, [FromQuery] string? conductores,
            [FromQuery] string? clasificarPor, [FromQuery] string? vista, CancellationToken ct)
        {
            string clasificar = (clasificarPor ?? "vehiculos").Trim().ToLowerInvariant();
            if (clasificar != "vehiculos" && clasificar != "conductores")
            {
                return BadRequest(new { mensaje = "clasificarPor debe ser vehiculos o conductores." });
            }

            string vistaElegida = (vista ?? "simplificada").Trim().ToLowerInvariant();
            if (vistaElegida != "simplificada" && vistaElegida != "detallada")
            {
                return BadRequest(new { mensaje = "vista debe ser simplificada o detallada." });
            }

            var (cuenta, rango, error) = Validar(codusuario, periodo, desde, hasta);
            if (error != null) return error;

            try
            {
                var calculo = await _servicio.CalcularAsync(cuenta!, rango!, Lista(placas), ct);

                List<ConduccionVehiculo>? vehiculos = null;
                List<ConduccionConductorResumen>? lista = null;

                if (clasificar == "vehiculos")
                {
                    vehiculos = ConduccionConsulta.PorVehiculo(calculo.Placas, calculo.Acumulados, calculo.Registrados, calculo.Config);
                }
                else
                {
                    lista = ConduccionConsulta.PorConductor(calculo.Acumulados, calculo.Registrados, calculo.Config);

                    var filtro = Lista(conductores);
                    if (filtro != null)
                    {
                        var codigos = new HashSet<string>(filtro.Select(c => c.Equals("ninguno", StringComparison.OrdinalIgnoreCase) ? "" : c),
                            StringComparer.OrdinalIgnoreCase);
                        lista = lista.Where(c => codigos.Contains(c.CodigoIbutton)).ToList();
                    }
                }

                var bytes = await ConduccionExcel.GenerarAsync(clasificar, vistaElegida == "detallada", rango!, vehiculos, lista);
                string nombre = $"conduccion_eficiente_{clasificar}_{rango!.Desde:yyyyMMdd}_{rango.Hasta:yyyyMMdd}.xlsx";

                return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nombre);
            }
            catch (TraccarReporteException ex)
            {
                return StatusCode(502, new { mensaje = "No se pudieron obtener los eventos de Traccar.", error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al generar el Excel.", error = ex.Message });
            }
        }

        // GET api/conduccioneficiente/configuracion?codusuario=movilbus
        // Puntos que descuenta cada evento por cada 100 km (se parte de 10), umbrales y km mínimos.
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
                return Ok(await _readOnlyUow.ConduccionEficienteRepository.GetConfig(codusuario.Trim()) ?? new ConduccionConfig());
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener la configuración.", error = ex.Message });
            }
        }

        // PUT api/conduccioneficiente/configuracion?codusuario=movilbus
        // Body: { "ptsFrenada": 1, "ptsAceleracion": 0.5, "ptsGiro": 0.75, "ptsExceso": 1, "velAltaKmh": 50, "rpmMax": 2500, "kmMinimo": 10 }
        // Reemplaza toda la configuración. Se aplica a cualquier consulta posterior, de cualquier fecha.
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
                await _uow.ConduccionEficienteRepository.GuardarConfig(codusuario.Trim(), config);
                _uow.SaveChanges();

                return Ok(config);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al guardar la configuración.", error = ex.Message });
            }
        }

        private static List<string>? Lista(string? texto)
        {
            var lista = (texto ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            return lista.Count == 0 ? null : lista;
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
                    return (null, null, BadRequest(new { mensaje = "El parámetro desde no es una fecha válida (ej. 2026-12-08T02:00)." }));
                }
                desdeFecha = d;
            }

            if (!string.IsNullOrWhiteSpace(hasta))
            {
                if (!PeriodosConduccion.TryParseFecha(hasta, out var h))
                {
                    return (null, null, BadRequest(new { mensaje = "El parámetro hasta no es una fecha válida (ej. 2026-12-10T23:59)." }));
                }
                hastaFecha = h;
            }

            var (rango, error) = PeriodosConduccion.Resolver(periodo, desdeFecha, hastaFecha, PeriodosConduccion.AhoraPeru());

            if (rango == null)
            {
                return (null, null, BadRequest(new { mensaje = error }));
            }

            if ((rango.Hasta - rango.Desde).TotalDays > PeriodosConduccion.MaxDiasConsulta)
            {
                return (null, null, BadRequest(new { mensaje = $"El rango no puede superar {PeriodosConduccion.MaxDiasConsulta} días." }));
            }

            return (codusuario.Trim(), rango, null);
        }
    }
}
