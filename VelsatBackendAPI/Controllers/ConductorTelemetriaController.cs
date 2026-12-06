using Microsoft.AspNetCore.Mvc;
using MySql.Data.MySqlClient;
using System.Text.RegularExpressions;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Controllers
{
    // CRUD de conductores de telemetría (tabla conductor_telemetria). Primero se guarda en la base de
    // datos y, solo si eso sale bien, se replica en Traccar. Si Traccar falla no se deshace nada:
    // la respuesta lo informa y traccar_sync queda en 0.
    [Route("api/[controller]")]
    [ApiController]
    public class ConductorTelemetriaController : ControllerBase
    {
        private const int ErrorClaveDuplicada = 1062;
        private static readonly Regex FormatoIbutton = new("^[0-9A-F]{16}$", RegexOptions.Compiled);

        private readonly IReadOnlyUnitOfWork _readOnlyUow;
        private readonly IUnitOfWork _uow;
        private readonly ITraccarService _traccarService;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ConductorTelemetriaController> _logger;

        public ConductorTelemetriaController(
            IReadOnlyUnitOfWork readOnlyUow,
            IUnitOfWork uow,
            ITraccarService traccarService,
            IServiceScopeFactory scopeFactory,
            ILogger<ConductorTelemetriaController> logger)
        {
            _readOnlyUow = readOnlyUow;
            _uow = uow;
            _traccarService = traccarService;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        // GET api/conductortelemetria?codusuario=...
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] string codusuario)
        {
            if (string.IsNullOrWhiteSpace(codusuario))
            {
                return BadRequest(new { mensaje = "El parámetro codusuario es requerido." });
            }

            try
            {
                var conductores = await _readOnlyUow.ConductorTelemetriaRepository.GetByUsuario(codusuario.Trim());
                return Ok(conductores);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener los conductores.", error = ex.Message });
            }
        }

        // GET api/conductortelemetria/{id}
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            try
            {
                var conductor = await _readOnlyUow.ConductorTelemetriaRepository.GetById(id);

                if (conductor == null)
                {
                    return NotFound(new { mensaje = "No se encontró el conductor." });
                }

                return Ok(conductor);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al obtener el conductor.", error = ex.Message });
            }
        }

        // POST api/conductortelemetria
        [HttpPost]
        public async Task<IActionResult> Insert([FromBody] ConductorTelemetriaRequest conductor)
        {
            string? error = NormalizarYValidar(conductor);
            if (error != null)
            {
                return BadRequest(new { mensaje = error });
            }

            int id;

            try
            {
                var duplicado = await BuscarDuplicado(conductor, null);
                if (duplicado != null)
                {
                    return duplicado;
                }

                id = await _uow.ConductorTelemetriaRepository.Insert(conductor);
                _uow.SaveChanges();
            }
            catch (MySqlException ex) when (ex.Number == ErrorClaveDuplicada)
            {
                return DuplicadoPorClave(ex);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al crear el conductor.", error = ex.Message });
            }

            // Sin iButton no se llama a Traccar: se enviará cuando se le asigne al editar.
            if (conductor.CodigoIbutton == null)
            {
                return Ok(new { mensaje = "Conductor creado correctamente.", id, traccarSync = false });
            }

            var traccar = await _traccarService.CrearConductorAsync(NombreCompleto(conductor), conductor.CodigoIbutton);

            if (!traccar.Exito)
            {
                return Ok(new { mensaje = "Conductor creado, pero no se pudo registrar en Traccar.", id, traccarSync = false, errorTraccar = traccar.Error });
            }

            if (!GuardarEstadoTraccar(id, traccar.DriverId, true, out string? errorBd))
            {
                return Ok(new { mensaje = "Conductor creado en la base de datos y en Traccar, pero no se pudo guardar el id de Traccar.", id, traccarDriverId = traccar.DriverId, traccarSync = false, error = errorBd });
            }

            return Ok(new { mensaje = "Conductor creado correctamente.", id, traccarDriverId = traccar.DriverId, traccarSync = true });
        }

        // PUT api/conductortelemetria/{id}
        // Reemplaza todos los campos: un campo opcional que no se envíe queda vacío.
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] ConductorTelemetriaRequest conductor)
        {
            string? error = NormalizarYValidar(conductor);
            if (error != null)
            {
                return BadRequest(new { mensaje = error });
            }

            int? traccarDriverId;

            try
            {
                var actual = await _readOnlyUow.ConductorTelemetriaRepository.GetById(id);
                if (actual == null)
                {
                    return NotFound(new { mensaje = "No se encontró el conductor." });
                }

                var duplicado = await BuscarDuplicado(conductor, id);
                if (duplicado != null)
                {
                    return duplicado;
                }

                traccarDriverId = actual.TraccarDriverId;

                await _uow.ConductorTelemetriaRepository.Update(id, conductor);
                _uow.SaveChanges();
            }
            catch (MySqlException ex) when (ex.Number == ErrorClaveDuplicada)
            {
                return DuplicadoPorClave(ex);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al actualizar el conductor.", error = ex.Message });
            }

            TraccarResultado traccar;
            int? nuevoDriverId = traccarDriverId;

            if (conductor.CodigoIbutton == null)
            {
                // Nunca estuvo en Traccar y sigue sin iButton: no hay nada que replicar.
                if (traccarDriverId == null)
                {
                    return Ok(new { mensaje = "Conductor actualizado correctamente.", id, traccarSync = false });
                }

                // Se le quitó el iButton: se elimina de Traccar.
                traccar = await _traccarService.EliminarConductorAsync(traccarDriverId.Value);
                nuevoDriverId = null;
            }
            else if (traccarDriverId == null)
            {
                // Se le asigna el iButton por primera vez (o falló el alta anterior): se crea en Traccar.
                traccar = await _traccarService.CrearConductorAsync(NombreCompleto(conductor), conductor.CodigoIbutton);
                nuevoDriverId = traccar.DriverId;
            }
            else
            {
                traccar = await _traccarService.EditarConductorAsync(traccarDriverId.Value, NombreCompleto(conductor), conductor.CodigoIbutton);
            }

            if (!traccar.Exito)
            {
                return Ok(new { mensaje = "Conductor actualizado, pero no se pudo actualizar en Traccar.", id, traccarDriverId, traccarSync = false, errorTraccar = traccar.Error });
            }

            bool sincronizado = nuevoDriverId != null;

            if (!GuardarEstadoTraccar(id, nuevoDriverId, sincronizado, out string? errorBd))
            {
                return Ok(new { mensaje = "Conductor actualizado y replicado en Traccar, pero no se pudo guardar el estado de sincronización.", id, traccarDriverId = nuevoDriverId, traccarSync = false, error = errorBd });
            }

            return Ok(new { mensaje = "Conductor actualizado correctamente.", id, traccarDriverId = nuevoDriverId, traccarSync = sincronizado });
        }

        // DELETE api/conductortelemetria/{id}
        // Eliminación física en la base de datos y, después, en Traccar.
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            int? traccarDriverId;

            try
            {
                var actual = await _readOnlyUow.ConductorTelemetriaRepository.GetById(id);
                if (actual == null)
                {
                    return NotFound(new { mensaje = "No se encontró el conductor." });
                }

                traccarDriverId = actual.TraccarDriverId;

                int filas = await _uow.ConductorTelemetriaRepository.Delete(id);
                _uow.SaveChanges();

                if (filas == 0)
                {
                    return NotFound(new { mensaje = "No se encontró el conductor." });
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al eliminar el conductor.", error = ex.Message });
            }

            if (traccarDriverId == null)
            {
                return Ok(new { mensaje = "Conductor eliminado correctamente.", id });
            }

            var traccar = await _traccarService.EliminarConductorAsync(traccarDriverId.Value);

            if (!traccar.Exito)
            {
                // La fila ya no existe: este log y la respuesta son el único rastro del id en Traccar.
                _logger.LogError("Conductor {Id} eliminado de la BD pero sigue en Traccar con id {DriverId}", id, traccarDriverId);
                return Ok(new { mensaje = "Conductor eliminado de la base de datos, pero no se pudo eliminar en Traccar.", id, traccarDriverId, errorTraccar = traccar.Error });
            }

            return Ok(new { mensaje = "Conductor eliminado correctamente.", id });
        }

        // Revisa antes de escribir que el iButton y el DNI no pertenezcan a otro conductor de la misma
        // cuenta. Devuelve la respuesta 409 o null si no hay choque.
        private async Task<IActionResult?> BuscarDuplicado(ConductorTelemetriaRequest conductor, int? excluirId)
        {
            var repo = _readOnlyUow.ConductorTelemetriaRepository;

            if (conductor.CodigoIbutton != null
                && await repo.ExisteCodigoIbutton(conductor.Codusuario!, conductor.CodigoIbutton, excluirId))
            {
                return IbuttonRepetido();
            }

            if (conductor.Dni != null && await repo.ExisteDni(conductor.Codusuario!, conductor.Dni, excluirId))
            {
                return DniRepetido();
            }

            return null;
        }

        // _uow ya se confirmó (solo admite un SaveChanges), así que el resultado de Traccar se
        // guarda con uno nuevo. No lanza: el conductor ya quedó guardado.
        private bool GuardarEstadoTraccar(int id, int? traccarDriverId, bool traccarSync, out string? error)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

                uow.ConductorTelemetriaRepository
                    .ActualizarEstadoTraccar(id, traccarDriverId, traccarSync)
                    .GetAwaiter().GetResult();
                uow.SaveChanges();

                error = null;
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo guardar el estado de Traccar del conductor {Id} (id Traccar {DriverId})", id, traccarDriverId);
                error = ex.Message;
                return false;
            }
        }

        // Recorta los textos, convierte los vacíos en null, normaliza el código iButton (mayúsculas y
        // sin espacios) y el estado. Devuelve el mensaje de error o null si todo es válido.
        private static string? NormalizarYValidar(ConductorTelemetriaRequest conductor)
        {
            static string? Limpiar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

            conductor.Codusuario = Limpiar(conductor.Codusuario);
            conductor.Nombres = Limpiar(conductor.Nombres);
            conductor.Apellidos = Limpiar(conductor.Apellidos);
            conductor.Dni = Limpiar(conductor.Dni);
            conductor.Telefono = Limpiar(conductor.Telefono);
            conductor.Estado = (Limpiar(conductor.Estado) ?? "A").ToUpperInvariant();

            string codigo = new string((conductor.CodigoIbutton ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            conductor.CodigoIbutton = codigo.Length == 0 ? null : codigo;

            // Basta con nombres o apellidos: muchos conductores tienen el nombre completo en apellidos.
            // La tabla no admite NULL en esas columnas, así que el que falte se guarda vacío.
            if (conductor.Codusuario == null || (conductor.Nombres == null && conductor.Apellidos == null))
            {
                return "Los campos codusuario y nombres o apellidos son requeridos.";
            }

            conductor.Nombres ??= "";
            conductor.Apellidos ??= "";

            if (conductor.CodigoIbutton != null && !FormatoIbutton.IsMatch(conductor.CodigoIbutton))
            {
                return "El código iButton debe tener 16 caracteres hexadecimales (0-9, A-F).";
            }

            if (conductor.Estado != "A" && conductor.Estado != "I")
            {
                return "El estado debe ser A (activo) o I (inactivo).";
            }

            return null;
        }

        private static string NombreCompleto(ConductorTelemetriaRequest conductor) =>
            $"{conductor.Nombres} {conductor.Apellidos}".Trim();

        // Si la verificación previa no alcanzó a verlo (dos peticiones simultáneas), la clave única de
        // MySQL lo detiene: el nombre de la clave dice cuál campo chocó.
        private ConflictObjectResult DuplicadoPorClave(MySqlException ex) =>
            ex.Message.Contains("uq_cuenta_dni", StringComparison.OrdinalIgnoreCase) ? DniRepetido() : IbuttonRepetido();

        private ConflictObjectResult IbuttonRepetido() =>
            Conflict(new { mensaje = "El código iButton ya está asignado a otro conductor." });

        private ConflictObjectResult DniRepetido() =>
            Conflict(new { mensaje = "El DNI ya está registrado en otro conductor." });
    }
}
