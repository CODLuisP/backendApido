using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using VelsatBackendAPI.Data.Services;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Controllers
{
    // APIs del Resumen de Telemetría: eventos de combustible, mantenimientos y configuración de unidades.
    // Todas requieren el token de la cuenta.
    public partial class TelemetriaController
    {
        // GET api/telemetria/combustible/eventos?codusuario=movilbus&periodo=ultimos_7_dias&tipos=recarga,caida
        [HttpGet("combustible/eventos")]
        [TokenCuenta]
        public async Task<IActionResult> EventosCombustible(
            [FromQuery] string codusuario, [FromQuery] string? periodo,
            [FromQuery] string? desde, [FromQuery] string? hasta,
            [FromQuery] string? placas, [FromQuery] string? tipos)
        {
            string cuenta = codusuario.Trim();

            DateTime? desdeFecha = null, hastaFecha = null;
            if (!string.IsNullOrWhiteSpace(desde))
            {
                if (!PeriodosConduccion.TryParseFecha(desde, out var d)) return Mal("El parámetro desde no es una fecha válida.");
                desdeFecha = d;
            }
            if (!string.IsNullOrWhiteSpace(hasta))
            {
                if (!PeriodosConduccion.TryParseFecha(hasta, out var h)) return Mal("El parámetro hasta no es una fecha válida.");
                hastaFecha = h;
            }

            var (rango, error) = PeriodosConduccion.Resolver(periodo, desdeFecha, hastaFecha, PeriodosConduccion.AhoraPeru());
            if (rango == null) return Mal(error!);
            if ((rango.Hasta - rango.Desde).TotalDays > PeriodosConduccion.MaxDiasConsulta)
                return Mal($"El rango no puede superar {PeriodosConduccion.MaxDiasConsulta} días.");

            var tiposFiltro = Separar(tipos)?.Select(t => t.ToLowerInvariant()).ToHashSet();
            if (tiposFiltro != null && tiposFiltro.Any(t => t is not ("recarga" or "caida")))
                return Mal("tipos solo admite: recarga, caida.");

            try
            {
                var repo = _readOnlyUow.ConduccionEficienteRepository;
                var (elegidas, ajena) = Elegir(await repo.GetPlacas(cuenta), Separar(placas));
                if (ajena != null) return Mal($"La placa {ajena} no es de la cuenta.");

                var capacidades = (await repo.GetUnidadesConfig(cuenta))
                    .ToDictionary(u => u.Placa!, u => u.CapacidadTanqueGal, StringComparer.OrdinalIgnoreCase);

                // Un margen a los lados para no perder los cambios que cruzan el inicio o el fin.
                var registros = await repo.GetRegistrosNivel(cuenta, elegidas,
                    rango.DesdeUnix - CombustibleEventosCalculador.VentanaSeg,
                    rango.HastaUnix + CombustibleEventosCalculador.VentanaSeg);

                var eventos = registros.GroupBy(r => r.Placa, StringComparer.OrdinalIgnoreCase)
                    .SelectMany(g => CombustibleEventosCalculador.Detectar(g.ToList(), capacidades.GetValueOrDefault(g.Key)))
                    .Where(e => e.HoraUnix >= rango.DesdeUnix && e.HoraUnix <= rango.HastaUnix)
                    .Where(e => tiposFiltro == null || tiposFiltro.Contains(e.Tipo))
                    .OrderByDescending(e => e.HoraUnix)
                    .ToList();

                var codigos = eventos.Select(e => e.CodigoIbutton).Where(c => c != "").Distinct().ToList();
                var registrados = (await repo.GetConductores(cuenta, codigos))
                    .ToDictionary(c => c.CodigoIbutton, StringComparer.OrdinalIgnoreCase);

                foreach (var e in eventos)
                {
                    if (registrados.TryGetValue(e.CodigoIbutton, out var c)) e.Conductor = $"{c.Nombres} {c.Apellidos}".Trim();
                }

                var recargas = eventos.Where(e => e.Tipo == "recarga").ToList();
                var caidas = eventos.Where(e => e.Tipo == "caida").ToList();

                return Ok(new CombustibleEventosResponse
                {
                    Periodo = rango,
                    Totales = new CombustibleEventosTotales
                    {
                        Recargas = recargas.Count,
                        GalonesRecargados = recargas.Any(e => e.Galones != null) ? recargas.Sum(e => e.Galones ?? 0) : null,
                        Caidas = caidas.Count,
                        GalonesCaida = caidas.Any(e => e.Galones != null) ? caidas.Sum(e => e.Galones ?? 0) : null
                    },
                    Eventos = eventos
                });
            }
            catch (Exception ex)
            {
                return Falla("Error al obtener los eventos de combustible.", ex);
            }
        }

        [HttpGet("mantenimientos")]
        [TokenCuenta]
        public async Task<IActionResult> GetMantenimientos(
            [FromQuery] string codusuario, [FromQuery] string? placas, [FromQuery] string? estado)
        {
            string cuenta = codusuario.Trim();

            var estados = Separar(estado)?.Select(e => e.ToLowerInvariant()).ToHashSet();
            if (estados != null && estados.Any(e => e is not ("vencido" or "proximo" or "ok" or "sin_dato")))
                return Mal("estado solo admite: vencido, proximo, ok, sin_dato.");

            try
            {
                var repo = _readOnlyUow.ConduccionEficienteRepository;
                var (elegidas, ajena) = Elegir(await repo.GetPlacas(cuenta), Separar(placas));
                if (ajena != null) return Mal($"La placa {ajena} no es de la cuenta.");

                var lista = (await repo.GetMantenimientos(cuenta))
                    .Where(m => elegidas.Contains(m.Placa!, StringComparer.OrdinalIgnoreCase))
                    .ToList();

                await Calcular(cuenta, lista);

                return Ok(lista
                    .Where(m => estados == null || estados.Contains(m.Estado))
                    .OrderBy(m => m.AvancePct == null)
                    .ThenByDescending(m => m.AvancePct)
                    .ToList());
            }
            catch (Exception ex)
            {
                return Falla("Error al obtener los mantenimientos.", ex);
            }
        }

        [HttpPost("mantenimientos")]
        [TokenCuenta]
        public Task<IActionResult> CrearMantenimiento(
            [FromQuery] string codusuario, [FromBody] MantenimientoSolicitud solicitud) =>
            Guardar(codusuario.Trim(), null, solicitud);

        [HttpPut("mantenimientos/{id:int}")]
        [TokenCuenta]
        public Task<IActionResult> ActualizarMantenimiento(
            [FromQuery] string codusuario, int id, [FromBody] MantenimientoSolicitud solicitud) =>
            Guardar(codusuario.Trim(), id, solicitud);

        [HttpDelete("mantenimientos/{id:int}")]
        [TokenCuenta]
        public async Task<IActionResult> EliminarMantenimiento([FromQuery] string codusuario, int id)
        {
            try
            {
                if (!await _uow.ConduccionEficienteRepository.EliminarMantenimiento(codusuario.Trim(), id))
                    return NotFound(new { mensaje = "El mantenimiento no existe." });

                _uow.SaveChanges();
                return Ok(new { mensaje = "Mantenimiento eliminado." });
            }
            catch (Exception ex)
            {
                return Falla("Error al eliminar el mantenimiento.", ex);
            }
        }

        [HttpGet("unidades/configuracion")]
        [TokenCuenta]
        public async Task<IActionResult> GetUnidadesConfig([FromQuery] string codusuario)
        {
            try
            {
                return Ok(await LeerConfig(codusuario.Trim()));
            }
            catch (Exception ex)
            {
                return Falla("Error al obtener la configuración de unidades.", ex);
            }
        }

        [HttpPut("unidades/configuracion")]
        [TokenCuenta]
        public async Task<IActionResult> PutUnidadesConfig([FromQuery] string codusuario, [FromBody] UnidadesConfig config)
        {
            string cuenta = codusuario.Trim();

            if (config == null || !config.PrecioEnviado) return Mal("precioGalon se debe enviar siempre.");
            if (config.PrecioGalon is <= 0 or > 100) return Mal("precioGalon debe ser mayor que 0 y hasta 100.");

            var unidades = config.Unidades ?? new List<UnidadConfig>();

            try
            {
                // Todo se valida antes de guardar: si una placa falla, no se guarda nada.
                var propias = await _readOnlyUow.ConduccionEficienteRepository.GetPlacas(cuenta);

                foreach (var u in unidades)
                {
                    var placa = propias.FirstOrDefault(p => p.Equals(u.Placa?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (placa == null) return Mal($"La placa {u.Placa} no es de la cuenta.");
                    u.Placa = placa;

                    if (u.CapacidadTanqueGal is <= 0 or > 1000) return Mal($"{placa}: capacidadTanqueGal debe ser mayor que 0 y hasta 1000.");
                    if (u.MetaKmGal is <= 0 or > 200) return Mal($"{placa}: metaKmGal debe ser mayor que 0 y hasta 200.");
                }

                var repo = _uow.ConduccionEficienteRepository;
                await repo.GuardarPrecioGalon(cuenta, config.PrecioGalon);
                foreach (var u in unidades) await repo.GuardarUnidadConfig(cuenta, u);
                _uow.SaveChanges();

                return Ok(await LeerConfig(cuenta));
            }
            catch (Exception ex)
            {
                return Falla("Error al guardar la configuración de unidades.", ex);
            }
        }

        // ---------- utilidades

        private async Task<object> LeerConfig(string cuenta)
        {
            var repo = _readOnlyUow.ConduccionEficienteRepository;
            var guardadas = (await repo.GetUnidadesConfig(cuenta))
                .ToDictionary(u => u.Placa!, StringComparer.OrdinalIgnoreCase);

            return new
            {
                precioGalon = await repo.GetPrecioGalon(cuenta),
                unidades = (await repo.GetPlacas(cuenta)).Select(p => new UnidadConfig
                {
                    Placa = p,
                    CapacidadTanqueGal = guardadas.GetValueOrDefault(p)?.CapacidadTanqueGal,
                    MetaKmGal = guardadas.GetValueOrDefault(p)?.MetaKmGal
                }).ToList()
            };
        }

        private async Task Calcular(string cuenta, IReadOnlyList<Mantenimiento> lista)
        {
            foreach (var grupo in lista.GroupBy(m => m.Placa!, StringComparer.OrdinalIgnoreCase))
            {
                var lectura = await _readOnlyUow.ConduccionEficienteRepository.GetUltimaLectura(cuenta, grupo.Key);
                foreach (var m in grupo) MantenimientoCalculo.Calcular(m, lectura);
            }
        }

        private async Task<IActionResult> Guardar(string cuenta, int? id, MantenimientoSolicitud s)
        {
            s.Placa = s.Placa?.Trim();
            s.Servicio = s.Servicio?.Trim();
            s.Observacion = string.IsNullOrWhiteSpace(s.Observacion) ? null : s.Observacion.Trim();
            s.UltimaFecha = string.IsNullOrWhiteSpace(s.UltimaFecha) ? null : s.UltimaFecha.Trim();

            if (string.IsNullOrEmpty(s.Placa)) return Mal("Falta placa.");
            if (string.IsNullOrEmpty(s.Servicio) || s.Servicio.Length > 100) return Mal("servicio es obligatorio, hasta 100 caracteres.");
            if (s.CadaKm == null && s.CadaHoras == null) return Mal("Indica cadaKm, cadaHoras o ambos.");
            if (s.CadaKm <= 0 || s.CadaHoras <= 0) return Mal("cadaKm y cadaHoras deben ser mayores que 0.");
            if (s.CadaKm != null && s.UltimoKm == null) return Mal("Falta ultimoKm.");
            if (s.CadaHoras != null && s.UltimoHoras == null) return Mal("Falta ultimoHoras.");
            if (s.UltimoKm < 0 || s.UltimoHoras < 0) return Mal("ultimoKm y ultimoHoras no pueden ser negativos.");
            if (new[] { s.CadaKm, s.UltimoKm, s.CadaHoras, s.UltimoHoras }.Any(v => v > 99_999_999)) return Mal("Hay un número demasiado grande.");
            if (s.UltimaFecha != null && !DateTime.TryParseExact(s.UltimaFecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                return Mal("ultimaFecha debe tener el formato yyyy-MM-dd.");
            if (s.Observacion?.Length > 250) return Mal("observacion admite hasta 250 caracteres.");

            try
            {
                var placas = await _readOnlyUow.ConduccionEficienteRepository.GetPlacas(cuenta);
                var placa = placas.FirstOrDefault(p => p.Equals(s.Placa, StringComparison.OrdinalIgnoreCase));
                if (placa == null) return Mal($"La placa {s.Placa} no es de la cuenta.");
                s.Placa = placa;

                var repo = _uow.ConduccionEficienteRepository;
                int guardado;

                if (id == null)
                {
                    guardado = await repo.InsertarMantenimiento(cuenta, s);
                }
                else
                {
                    if ((await repo.GetMantenimientos(cuenta)).All(m => m.Id != id))
                        return NotFound(new { mensaje = "El mantenimiento no existe." });

                    await repo.ActualizarMantenimiento(cuenta, id.Value, s);
                    guardado = id.Value;
                }

                _uow.SaveChanges();

                var registro = (await _readOnlyUow.ConduccionEficienteRepository.GetMantenimientos(cuenta))
                    .First(m => m.Id == guardado);
                await Calcular(cuenta, new[] { registro });

                return id == null ? StatusCode(201, registro) : Ok(registro);
            }
            catch (Exception ex)
            {
                return Falla("Error al guardar el mantenimiento.", ex);
            }
        }

        // Sin filtro, todas las unidades con telemetría. Devuelve aparte la primera placa que no es de la cuenta.
        private static (List<string> Elegidas, string? Ajena) Elegir(List<string> propias, List<string>? filtro)
        {
            if (filtro == null) return (propias, null);

            var ajena = filtro.FirstOrDefault(f => !propias.Contains(f, StringComparer.OrdinalIgnoreCase));
            return (propias.Where(p => filtro.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList(), ajena);
        }

        private static List<string>? Separar(string? texto)
        {
            var lista = (texto ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            return lista.Count == 0 ? null : lista;
        }

        private IActionResult Mal(string mensaje) => BadRequest(new { mensaje });

        private IActionResult Falla(string mensaje, Exception ex) => StatusCode(500, new { mensaje, error = ex.Message });
    }
}
