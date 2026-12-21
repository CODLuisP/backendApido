using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Controllers
{
    [Route("api/telemetria")]
    [ApiController]
    public partial class TelemetriaController : ControllerBase
    {
        private const int MaxEventos = 2000;

        private readonly IReadOnlyUnitOfWork _readOnlyUow;

        private readonly IUnitOfWork _uow;

        public TelemetriaController(IReadOnlyUnitOfWork readOnlyUow, IUnitOfWork uow)
        {
            _uow = uow;
            _readOnlyUow = readOnlyUow;
        }

        // POST api/telemetria/posiciones-eventos
        // Body: { "codusuario": "movilbus", "placa": "834-d6y950",
        //         "eventos": [ { "positionId": 123, "hora": "2026-12-08T12:21:36Z" } ] }
        //
        // Ubica cada evento de Traccar (ubicación, coordenadas, velocidad) en nuestra base, que conserva
        // las posiciones de cualquier fecha (Traccar las borra a los 4 días). No guardamos el positionId de
        // Traccar, así que se toma el registro de esa placa más cercano a la hora, a ±60 s como máximo
        // (si hay dos a la misma distancia, el anterior). Sin registro, los campos vienen en null.
        // La respuesta trae un elemento por evento, en el mismo orden.
        [HttpPost("posiciones-eventos")]
        public async Task<IActionResult> PosicionesEventos([FromBody] PosicionesEventosSolicitud? solicitud)
        {
            if (solicitud == null || string.IsNullOrWhiteSpace(solicitud.Codusuario))
            {
                return BadRequest(new { mensaje = "Falta codusuario." });
            }

            if (string.IsNullOrWhiteSpace(solicitud.Placa))
            {
                return BadRequest(new { mensaje = "Falta placa." });
            }

            if (solicitud.Eventos == null || solicitud.Eventos.Count == 0)
            {
                return BadRequest(new { mensaje = "eventos no puede estar vacío." });
            }

            if (solicitud.Eventos.Count > MaxEventos)
            {
                return BadRequest(new { mensaje = $"eventos no puede tener más de {MaxEventos} elementos." });
            }

            var horas = new List<long?>(solicitud.Eventos.Count);
            for (int i = 0; i < solicitud.Eventos.Count; i++)
            {
                if (!DateTimeOffset.TryParse(solicitud.Eventos[i]?.Hora, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var hora))
                {
                    return BadRequest(new { mensaje = $"La hora del evento {i + 1} no es válida (ej. 2026-12-08T12:21:36Z)." });
                }
                horas.Add(hora.ToUnixTimeSeconds());
            }

            string cuenta = solicitud.Codusuario.Trim();
            string placa = solicitud.Placa.Trim();

            try
            {
                var repo = _readOnlyUow.ConduccionEficienteRepository;

                if (!await repo.PlacaEsDeCuenta(cuenta, placa))
                {
                    return BadRequest(new { mensaje = "La placa no pertenece a la cuenta." });
                }

                // Una sola consulta por todo el rango de horas; el cruce se hace en memoria.
                long desde = horas.Min()!.Value - PosicionesEventosCalculador.MaxDiferenciaSeg;
                long hasta = horas.Max()!.Value + PosicionesEventosCalculador.MaxDiferenciaSeg;

                var registros = await repo.GetRegistrosPosicion(cuenta, placa, desde, hasta);

                return Ok(PosicionesEventosCalculador.Ubicar(registros, solicitud.Eventos, horas));
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al ubicar los eventos.", error = ex.Message });
            }
        }
    }
}
