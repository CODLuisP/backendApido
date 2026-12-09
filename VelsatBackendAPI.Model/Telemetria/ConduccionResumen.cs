namespace VelsatBackendAPI.Model.Telemetria
{
    // Una fila de conduccion_resumen_diario: un día, un vehículo y un conductor ("" = Ningún conductor).
    public class ConduccionResumenFila
    {
        public DateTime Fecha { get; set; }
        public string Codusuario { get; set; } = "";
        public string Placa { get; set; } = "";
        public string CodigoIbutton { get; set; } = "";
        public decimal Km { get; set; }
        public int SegConduccion { get; set; }
        public decimal? Litros { get; set; }          // null = sin dato de combustible del CAN
        public int Frenadas { get; set; }
        public int Aceleraciones { get; set; }
        public int Giros { get; set; }
        public int Excesos { get; set; }
        public int SegRalenti { get; set; }
    }

    // Estado de un día en conduccion_resumen_control: P = parcial, C = cerrado, E = error.
    public class ConduccionResumenControl
    {
        public DateTime Fecha { get; set; }
        public string Estado { get; set; } = "";
        public int Intentos { get; set; }
    }

    // Lectura del contador de combustible del CAN (io83) en eventdata.
    public class LecturaCombustible
    {
        public string Placa { get; set; } = "";
        public long Timestamp { get; set; }
        public decimal Valor { get; set; }            // litros x 10
    }
}
