using Microsoft.AspNetCore.Mvc;
using VelsatBackendAPI.Data.Repositories;
using VelsatBackendAPI.Model.Administracion;

namespace VelsatBackendAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    //[Authorize]
    public class AdminController : ControllerBase
    {
        private readonly IReadOnlyUnitOfWork _readOnlyUow;  // ✅ Para GET
        private readonly IUnitOfWork _uow;

        public AdminController(IReadOnlyUnitOfWork readOnlyUow, IUnitOfWork uow)
        {
            _readOnlyUow = readOnlyUow;
            _uow = uow;
        }

        private static bool MotivoValido(string motivo) => !string.IsNullOrWhiteSpace(motivo) && motivo.Trim().Length >= 6;

        [HttpGet("Usuarios")]
        public async Task<IActionResult> GetAllUsers()
        {
            try
            {
                var users = await _readOnlyUow.AdminRepository.GetAllUsers();
                return Ok(users);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los usuarios", error = ex.Message });
            }
        }

        [HttpPut("UpdateUser")]
        public async Task<IActionResult> UpdateUser([FromBody] Usuarioadmin usuario, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (usuario == null)
                {
                    return BadRequest(new { message = "El usuario no puede ser nulo" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.UpdateUser(usuario);

                if (rowsAffected == 0)
                {
                    return NotFound(new { message = "Usuario no encontrado" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Usuarios", "Actualizar", usuario.AccountID, $"Se actualizó el usuario {usuario.AccountID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Usuario actualizado correctamente", rowsAffected });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al actualizar el usuario", error = ex.Message });
            }
        }

        [HttpDelete("DeleteUsuario/{accountID}")]
        public async Task<IActionResult> DeleteUser(string accountID, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (string.IsNullOrEmpty(accountID))
                {
                    return BadRequest(new { message = "El accountID no puede ser nulo o vacío" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.DeleteUser(accountID);

                if (rowsAffected == 0)
                {
                    return NotFound(new { message = "Usuario no encontrado" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Usuarios", "Eliminar", accountID, $"Se eliminó el usuario {accountID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Usuario eliminado correctamente", accountID });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al eliminar el usuario", error = ex.Message });
            }
        }

        [HttpPost("InsertUsuario")]
        public async Task<IActionResult> InsertUser([FromBody] Usuarioadmin usuario, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (usuario == null)
                {
                    return BadRequest(new { message = "El usuario no puede ser nulo" });
                }

                if (string.IsNullOrEmpty(usuario.AccountID) || string.IsNullOrEmpty(usuario.Password))
                {
                    return BadRequest(new { message = "AccountID y Password son obligatorios" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.InsertUser(usuario);

                if (rowsAffected == 0)
                {
                    return StatusCode(500, new { message = "No se pudo insertar el usuario" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Usuarios", "Crear", usuario.AccountID, $"Se creó el usuario {usuario.AccountID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Usuario creado correctamente", accountID = usuario.AccountID });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al crear el usuario", error = ex.Message });
            }
        }

        [HttpGet("SubUsuarios")]
        public async Task<IActionResult> GetSubUsers()
        {
            try
            {
                var users = await _readOnlyUow.AdminRepository.GetSubUsers();
                return Ok(users);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los subusuarios", error = ex.Message });
            }
        }

        [HttpPost("InsertDeviceUser")]
        public async Task<IActionResult> InsertSubUser([FromBody] Deviceuser usuario, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (usuario == null)
                {
                    return BadRequest(new { message = "El device user no puede ser nulo" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.InsertSubUser(usuario);

                if (rowsAffected == 0)
                {
                    return StatusCode(500, new { message = "No se pudo insertar el device user" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "SubUsuarios", "Crear", usuario.UserId, $"Se creó el subusuario {usuario.UserId}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Device user creado correctamente", id = usuario.Id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al crear el device user", error = ex.Message });
            }
        }

        [HttpPut("UpdateDeviceUser")]
        public async Task<IActionResult> UpdateSubUser([FromBody] Deviceuser usuario, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (usuario == null)
                {
                    return BadRequest(new { message = "El device user no puede ser nulo" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.UpdateSubUser(usuario);

                if (rowsAffected == 0)
                {
                    return NotFound(new { message = "Device user no encontrado" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "SubUsuarios", "Actualizar", usuario.UserId, $"Se actualizó el subusuario {usuario.UserId}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Device user actualizado correctamente", rowsAffected });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al actualizar el device user", error = ex.Message });
            }
        }

        [HttpDelete("DeleteDeviceUser/{id}")]
        public async Task<IActionResult> DeleteSubUser(string id, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (string.IsNullOrEmpty(id))
                {
                    return BadRequest(new { message = "El id no puede ser nulo o vacío" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.DeleteSubUser(id);

                if (rowsAffected == 0)
                {
                    return NotFound(new { message = "Device user no encontrado" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "SubUsuarios", "Eliminar", id, $"Se eliminó el subusuario {id}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Device user eliminado correctamente", id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al eliminar el device user", error = ex.Message });
            }
        }

        [HttpGet("GetDevices")]
        public async Task<IActionResult> GetDevices()
        {
            try
            {
                var devices = await _readOnlyUow.AdminRepository.GetDevices();
                return Ok(devices);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener las unidades", error = ex.Message });
            }
        }

        [HttpPut("UpdateDevice")]
        public async Task<IActionResult> UpdateDevice([FromBody] DeviceAdmin device, string oldDeviceID, string oldAccountID, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var resultado = await _uow.AdminRepository.UpdateDevice(device, oldDeviceID, oldAccountID);

                if (resultado == 0)
                {
                    return NotFound(new { message = "Dispositivo no encontrado" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Unidades", "Actualizar", device.DeviceID, $"Se actualizó la unidad {device.DeviceID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Dispositivo actualizado correctamente", rowsAffected = resultado });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al actualizar el dispositivo", error = ex.Message });
            }
        }

        [HttpPost("InsertDevice")]
        public async Task<IActionResult> InsertDevice([FromBody] DeviceAdmin device, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var resultado = await _uow.AdminRepository.InsertDevice(device);

                if (resultado == 0)
                {
                    return BadRequest(new { message = "No se pudo crear el dispositivo" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Unidades", "Crear", device.DeviceID, $"Se creó la unidad {device.DeviceID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Dispositivo creado correctamente", rowsAffected = resultado });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al crear el dispositivo", error = ex.Message });
            }
        }

        [HttpDelete("DeleteDevice/{deviceID}/{accountID}")]
        public async Task<IActionResult> DeleteDevice(string deviceID, string accountID, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (string.IsNullOrEmpty(deviceID) || string.IsNullOrEmpty(accountID))
                {
                    return BadRequest(new { message = "El deviceID y accountID no pueden ser nulos o vacíos" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.DeleteDevice(deviceID, accountID);

                if (rowsAffected == 0)
                {
                    return NotFound(new { message = "Dispositivo no encontrado" });
                }

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Unidades", "Eliminar", deviceID, $"Se eliminó la unidad {deviceID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Dispositivo eliminado correctamente", deviceID, accountID });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al eliminar el dispositivo", error = ex.Message });
            }
        }

        [HttpGet("GetDevicesConex")]
        public async Task<IActionResult> GetConexDesconex()
        {
            try
            {
                var devices = await _readOnlyUow.AdminRepository.GetConexDesconex();
                return Ok(devices);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener las unidades", error = ex.Message });
            }
        }

        [HttpGet("GetUnidadesSutran")]
        public async Task<IActionResult> GetUnidadesSutran()
        {
            try
            {
                var devices = await _readOnlyUow.AdminRepository.GetUnidadesSutran();
                return Ok(devices);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener las unidades Sutran", error = ex.Message });
            }
        }

        [HttpPut("HabilitarSutran")]
        public async Task<IActionResult> HabilitarSutran(string accountID, string deviceID, char valor, [FromQuery] string actor, [FromQuery] string motivo)
        {
            try
            {
                if (string.IsNullOrEmpty(accountID) || string.IsNullOrEmpty(deviceID))
                {
                    return BadRequest(new { message = "El accountID y deviceID no pueden ser nulos o vacíos" });
                }

                if (!MotivoValido(motivo))
                {
                    return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });
                }

                var rowsAffected = await _uow.AdminRepository.HabilitarSutran(accountID, deviceID, valor);

                if (rowsAffected == 0)
                {
                    return NotFound(new { message = "Dispositivo no encontrado" });
                }

                var accionSutran = valor == '1' ? "Habilitar" : "Deshabilitar";
                await _uow.AdminRepository.RegistrarAuditoria(actor, "Sutran", accionSutran, deviceID, $"Se {(valor == '1' ? "habilitó" : "deshabilitó")} Sutran para la unidad {deviceID}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Sutran actualizado correctamente", accountID, deviceID, valor });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al actualizar Sutran", error = ex.Message });
            }
        }

        [HttpGet("GetAuditoriaSutran")]
        public async Task<IActionResult> GetUltimosRegistrosAuditoriaSutran(string accountID, string deviceID)
        {
            try
            {
                if (string.IsNullOrEmpty(accountID) || string.IsNullOrEmpty(deviceID))
                {
                    return BadRequest(new { message = "El accountID y deviceID no pueden ser nulos o vacíos" });
                }

                var registros = await _readOnlyUow.AdminRepository.GetUltimosRegistrosAuditoriaSutran(accountID, deviceID);
                return Ok(registros);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener la auditoría UTRAN", error = ex.Message });
            }
        }

        [HttpGet("GetAuditoriaGeneral")]
        public async Task<IActionResult> GetAuditoriaGeneral(int limit = 200, string modulo = null, string usuario = null)
        {
            try
            {
                var registros = await _readOnlyUow.AdminRepository.GetAuditoriaGeneral(limit, modulo, usuario);
                return Ok(registros);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener la auditoría general", error = ex.Message });
            }
        }

        // ---------- REDIRECCIÓN DE USUARIOS (web = serverprueba, mobile = servermobile) ----------

        private static string? TablaRedir(string canal) => canal?.ToLowerInvariant() switch
        {
            "web" => "serverprueba",
            "mobile" => "servermobile",
            _ => null
        };

        private static string? ValidarRedir(RedirUsuario? r)
        {
            if (r == null) return "El registro no puede ser nulo";
            if (string.IsNullOrWhiteSpace(r.Loginusu) || r.Loginusu.Trim().Length > 45) return "loginusu es obligatorio (máx. 45 caracteres)";
            if (string.IsNullOrWhiteSpace(r.Servidor) || r.Servidor.Trim().Length > 80) return "servidor es obligatorio (máx. 80 caracteres)";
            if (string.IsNullOrWhiteSpace(r.Tipo) || r.Tipo.Trim().Length > 20) return "tipo es obligatorio (máx. 20 caracteres)";
            r.Loginusu = r.Loginusu.Trim();
            r.Servidor = r.Servidor.Trim();
            r.Tipo = r.Tipo.Trim();
            return null;
        }

        [HttpGet("Redir/{canal}")]
        public async Task<IActionResult> GetRedir(string canal, [FromQuery] string loginusu)
        {
            var tabla = TablaRedir(canal);
            if (tabla == null) return BadRequest(new { message = "El canal debe ser 'web' o 'mobile'" });
            if (string.IsNullOrWhiteSpace(loginusu)) return BadRequest(new { message = "El loginusu es obligatorio" });

            try
            {
                var registros = await _readOnlyUow.AdminRepository.GetRedirByLogin(tabla, loginusu.Trim());
                return Ok(registros);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los registros de redirección", error = ex.Message });
            }
        }

        [HttpPost("Redir/{canal}")]
        public async Task<IActionResult> InsertRedir(string canal, [FromBody] RedirUsuario redir, [FromQuery] string actor, [FromQuery] string motivo)
        {
            var tabla = TablaRedir(canal);
            if (tabla == null) return BadRequest(new { message = "El canal debe ser 'web' o 'mobile'" });

            var error = ValidarRedir(redir);
            if (error != null) return BadRequest(new { message = error });

            if (!MotivoValido(motivo))
                return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });

            try
            {
                var id = await _uow.AdminRepository.InsertRedir(tabla, redir);

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Redir. Usuarios", "Crear", redir.Loginusu, $"Se creó la redirección {canal} de {redir.Loginusu} hacia {redir.Servidor} (tipo {redir.Tipo}). Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Registro creado correctamente", id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al crear el registro de redirección", error = ex.Message });
            }
        }

        [HttpPut("Redir/{canal}")]
        public async Task<IActionResult> UpdateRedir(string canal, [FromBody] RedirUsuario redir, [FromQuery] string actor, [FromQuery] string motivo)
        {
            var tabla = TablaRedir(canal);
            if (tabla == null) return BadRequest(new { message = "El canal debe ser 'web' o 'mobile'" });

            var error = ValidarRedir(redir);
            if (error != null) return BadRequest(new { message = error });

            if (!MotivoValido(motivo))
                return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });

            try
            {
                var rowsAffected = await _uow.AdminRepository.UpdateRedir(tabla, redir);

                if (rowsAffected == 0)
                    return NotFound(new { message = "Registro no encontrado" });

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Redir. Usuarios", "Actualizar", redir.Loginusu, $"Se actualizó la redirección {canal} #{redir.Id} de {redir.Loginusu} hacia {redir.Servidor} (tipo {redir.Tipo}). Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Registro actualizado correctamente", rowsAffected });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al actualizar el registro de redirección", error = ex.Message });
            }
        }

        [HttpDelete("Redir/{canal}/{id:int}")]
        public async Task<IActionResult> DeleteRedir(string canal, int id, [FromQuery] string loginusu, [FromQuery] string actor, [FromQuery] string motivo)
        {
            var tabla = TablaRedir(canal);
            if (tabla == null) return BadRequest(new { message = "El canal debe ser 'web' o 'mobile'" });

            if (!MotivoValido(motivo))
                return BadRequest(new { message = "El motivo es obligatorio y debe tener al menos 6 caracteres" });

            try
            {
                var rowsAffected = await _uow.AdminRepository.DeleteRedir(tabla, id);

                if (rowsAffected == 0)
                    return NotFound(new { message = "Registro no encontrado" });

                await _uow.AdminRepository.RegistrarAuditoria(actor, "Redir. Usuarios", "Eliminar", loginusu ?? id.ToString(), $"Se eliminó la redirección {canal} #{id} de {loginusu}. Motivo: {motivo.Trim()}");

                _uow.SaveChanges();

                return Ok(new { message = "Registro eliminado correctamente", id });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al eliminar el registro de redirección", error = ex.Message });
            }
        }
    }
}
