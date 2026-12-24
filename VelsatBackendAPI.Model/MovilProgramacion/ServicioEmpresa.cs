using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VelsatBackendAPI.Model.MovilProgramacion
{
    // Servicio de la app que una empresa ofrece a sus conductores (tabla servicio_empresa).
    public class ServicioEmpresa
    {
        public int Id { get; set; }
        public string? Codusuario { get; set; }
        // Clave fija: conductor | turismo | rutas. Decide qué pantalla abre la app.
        public string? Modulo { get; set; }
        // Nombre que ve el conductor en el selector (p. ej. "Menores").
        public string? Etiqueta { get; set; }
        public bool Activo { get; set; }
    }

    // Reglas de los servicios del conductor (columna taxi.modulos: texto JSON, p. ej. ["conductor","turismo"]).
    public static class ServiciosConductor
    {
        public const string Conductor = "conductor";
        public const string Turismo = "turismo";
        public const string Rutas = "rutas";

        public static readonly string[] Validos = { Conductor, Turismo, Rutas };

        public static string EtiquetaPredeterminada(string modulo)
        {
            return modulo switch
            {
                Conductor => "Servicios",
                Turismo => "Turismo",
                Rutas => "Rutas",
                _ => modulo
            };
        }

        public static List<string> Parsear(string? json)
        {
            var resultado = new List<string>();
            if (string.IsNullOrWhiteSpace(json)) return resultado;

            try
            {
                var claves = JsonSerializer.Deserialize<List<string>>(json);
                if (claves == null) return resultado;

                foreach (var clave in claves)
                {
                    var modulo = (clave ?? string.Empty).Trim().ToLowerInvariant();
                    if (Validos.Contains(modulo) && !resultado.Contains(modulo)) resultado.Add(modulo);
                }
            }
            catch (JsonException)
            {
            }

            return resultado;
        }

        public static string Serializar(IEnumerable<string> modulos)
        {
            var limpios = modulos
                .Select(m => (m ?? string.Empty).Trim().ToLowerInvariant())
                .Where(m => Validos.Contains(m))
                .Distinct()
                .ToList();
            return JsonSerializer.Serialize(limpios);
        }

        // El DNI tiene 8 dígitos; 9 si es un documento de extranjería.
        public static bool DniValido(string? dni)
        {
            return dni != null && (dni.Length == 8 || dni.Length == 9) && dni.All(c => c >= '0' && c <= '9');
        }
    }
}
