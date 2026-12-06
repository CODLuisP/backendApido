namespace VelsatBackendAPI.Model.Telemetria
{
    // Conductor de telemetría (tabla "conductor_telemetria").
    public class ConductorTelemetria
    {
        public int Id { get; set; }
        public string? Codusuario { get; set; }
        public string? CodigoIbutton { get; set; }
        public string? Nombres { get; set; }
        public string? Apellidos { get; set; }
        public string? Dni { get; set; }
        public string? Telefono { get; set; }

        // 'A' = activo, 'I' = inactivo.
        public string Estado { get; set; } = "A";

        // Último puntaje calculado (0-10). Lo escribe el proceso de conducción eficiente, no el CRUD.
        public decimal? Puntos { get; set; }

        // Los dos siguientes los administra el backend según la respuesta de Traccar.
        public int? TraccarDriverId { get; set; }
        public bool TraccarSync { get; set; }
    }
}
