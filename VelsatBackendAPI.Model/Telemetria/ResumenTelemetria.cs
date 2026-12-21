namespace VelsatBackendAPI.Model.Telemetria
{
    // ---------- Serie diaria

    public class ConduccionDia
    {
        public string Fecha { get; set; } = "";       // yyyy-MM-dd, hora de Perú
        public int UnidadesActivas { get; set; }
        public decimal Km { get; set; }
        public decimal? ConsumoTotalGal { get; set; }
        public decimal? ConsumoMedioKmGal { get; set; }
        public decimal? Puntos { get; set; }
        public int TiempoConduccionSeg { get; set; }
        public int RalentiSeg { get; set; }
        public int RalentiExcesivoSeg { get; set; }
        public int Frenadas { get; set; }
        public int Aceleraciones { get; set; }
        public int Giros { get; set; }
        public int Excesos { get; set; }
        public int Alarmas { get; set; }
    }

    public class ConduccionSerieResponse
    {
        public PeriodoConduccion Periodo { get; set; } = new();
        public List<ConduccionDia> Dias { get; set; } = new();
    }

    // ---------- Eventos de combustible

    public class RegistroNivel
    {
        public string Placa { get; set; } = "";
        public long Timestamp { get; set; }           // Unix, UTC
        public double? SpeedKph { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Address { get; set; }
        public long? NivelTanque { get; set; }        // io89, %
        public string? Conductor { get; set; }
    }

    public class EventoCombustible
    {
        public string Placa { get; set; } = "";
        public string Tipo { get; set; } = "";        // recarga | caida
        public string Hora { get; set; } = "";        // cuando terminó el cambio, hora de Perú
        public long HoraUnix { get; set; }
        public long DuracionSeg { get; set; }
        public int NivelAntesPct { get; set; }
        public int NivelDespuesPct { get; set; }
        public decimal? Galones { get; set; }
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public string? Direccion { get; set; }
        public string CodigoIbutton { get; set; } = "";
        public string? Conductor { get; set; }
    }

    public class CombustibleEventosTotales
    {
        public int Recargas { get; set; }
        public decimal? GalonesRecargados { get; set; }
        public int Caidas { get; set; }
        public decimal? GalonesCaida { get; set; }
    }

    public class CombustibleEventosResponse
    {
        public PeriodoConduccion Periodo { get; set; } = new();
        public CombustibleEventosTotales Totales { get; set; } = new();
        public List<EventoCombustible> Eventos { get; set; } = new();
    }

    // ---------- Mantenimientos

    public class MantenimientoSolicitud
    {
        public string? Placa { get; set; }
        public string? Servicio { get; set; }
        public decimal? CadaKm { get; set; }
        public decimal? UltimoKm { get; set; }
        public decimal? CadaHoras { get; set; }
        public decimal? UltimoHoras { get; set; }
        public string? UltimaFecha { get; set; }      // yyyy-MM-dd
        public string? Observacion { get; set; }
    }

    public class Mantenimiento : MantenimientoSolicitud
    {
        public int Id { get; set; }

        // Calculados al consultar.
        public decimal? KmActual { get; set; }
        public decimal? KmRestantes { get; set; }
        public decimal? HorasActual { get; set; }
        public decimal? HorasRestantes { get; set; }
        public decimal? AvancePct { get; set; }
        public string Estado { get; set; } = "sin_dato";
    }

    public class LecturaMotor
    {
        public long? Odometro { get; set; }           // io87, metros
        public long? HorasMotor { get; set; }         // io102, minutos
        public long? HorasEquipo { get; set; }        // io103, minutos
    }

    // ---------- Configuración de unidades

    public class UnidadConfig
    {
        public string? Placa { get; set; }
        public decimal? CapacidadTanqueGal { get; set; }
        public decimal? MetaKmGal { get; set; }
    }

    public class UnidadesConfig
    {
        private decimal? _precioGalon;

        public decimal? PrecioGalon
        {
            get => _precioGalon;
            set { _precioGalon = value; PrecioEnviado = true; }
        }

        // false si el cuerpo no trae precioGalon (distinto de enviarlo en null).
        [System.Text.Json.Serialization.JsonIgnore]
        public bool PrecioEnviado { get; private set; }

        public List<UnidadConfig>? Unidades { get; set; }
    }
}
