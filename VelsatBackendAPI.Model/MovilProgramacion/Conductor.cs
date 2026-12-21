using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace VelsatBackendAPI.Model.MovilProgramacion
{
    public class Conductor
    {
        public int Codigo { get; set; }
        public string? Nombres { get; set; }
        public string? Apellidos { get; set; }
        public string? Login { get; set; }
        public string? Clave { get; set; }
        public string? Telefono { get; set; }
        public string? Dni { get; set; }
        public string? Email { get; set; }
        public string? Turno { get; set; }
        public string? Horainicio { get; set; }
        public string? Unidadasig { get; set; }
        public string? Tipo { get; set; }
        public string? Brevete { get; set; }
        public string? Sctr { get; set; }
        public string? Direccion { get; set; }
        public string? Imagen { get; set; }
        public string? CatBrevete { get; set; }
        public string? FecValidBrevete { get; set; }
        public string? EstBrevete { get; set; }
        public string? Sexo { get; set; }
        public string? UnidadActual { get; set; }
        public string? Habilitado { get; set; }
        // '1' = conductor de Servicios Rutas (columna taxi.ruta, varchar(1)).
        public string? Ruta { get; set; }

        // Servicios que ve el conductor en la app (taxi.modulos, texto JSON). Null = el cliente no los envió: no se tocan.
        // '1' = conductor de turismo (columna taxi.turismo). Solo se devuelve en el listado; al guardar se calcula desde los servicios.
        public string? Turismo { get; set; }

        public string? ModulosTexto { get; set; }

        // Lista de servicios: conductor, turismo, rutas. En la respuesta sale como arreglo; en el envío, igual.
        public List<string> Modulos
        {
            get => ServiciosConductor.Parsear(ModulosTexto);
            set => ModulosTexto = value == null ? null : ServiciosConductor.Serializar(value);
        }
    }
}
