namespace VelsatBackendAPI.Model.Telemetria
{
    // Rango de fechas ya resuelto (hora de Perú, UTC-5) con el que se consulta eventdata.
    public class PeriodoConduccion
    {
        public string Tipo { get; set; } = "hoy";
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public long DesdeUnix { get; set; }
        public long HastaUnix { get; set; }
    }

    // Un conductor que manejó el vehículo dentro del período.
    public class ConduccionConductor
    {
        // Id en conductor_telemetria; null si el iButton leído no está registrado.
        public int? Id { get; set; }
        public string CodigoIbutton { get; set; } = "";

        // null si el iButton no está registrado en conductor_telemetria.
        public string? Nombre { get; set; }
        public bool Registrado { get; set; }
    }

    public class ConduccionVehiculo
    {
        public string Placa { get; set; } = "";

        // Conductores en el orden en que aparecieron dentro del período.
        public List<ConduccionConductor> Conductores { get; set; } = new();

        // true si hubo registros sin conductor, o si el vehículo no reportó nada en el período.
        public bool SinConductor { get; set; }
    }

    public class ConduccionVehiculosResponse
    {
        public PeriodoConduccion Periodo { get; set; } = new();
        public List<ConduccionVehiculo> Vehiculos { get; set; } = new();
    }
}
