namespace VelsatBackendAPI.Model.Telemetria
{
    // Respuestas de la API de Traccar que usa Conducción Eficiente. Unidades de Traccar:
    // distancia en metros, duración y engineHours en milisegundos, velocidad en nudos, fechas en UTC.

    public class TraccarEquipo
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";       // placa (= deviceID en gts)
        public string? UniqueId { get; set; }
        public TraccarEquipoAtributos? Attributes { get; set; }
    }

    public class TraccarEquipoAtributos
    {
        public double? SpeedLimit { get; set; }      // nudos
    }

    // GET api/reports/summary
    public class TraccarResumen
    {
        public int DeviceId { get; set; }
        public double Distance { get; set; }
    }

    // GET api/reports/trips
    public class TraccarViaje
    {
        public int DeviceId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public double Distance { get; set; }
        public long Duration { get; set; }
        public string? DriverUniqueId { get; set; }
    }

    // GET api/reports/stops
    public class TraccarParada
    {
        public int DeviceId { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public long Duration { get; set; }
        public long EngineHours { get; set; }
    }

    // GET api/reports/events
    public class TraccarEvento
    {
        public int Id { get; set; }
        public int DeviceId { get; set; }
        public string Type { get; set; } = "";       // "alarm" o "deviceOverspeed"
        public long? PositionId { get; set; }        // posición del evento (de ahí sale la velocidad)

        // Según la versión de Traccar la hora llega como eventTime o como serverTime.
        public DateTimeOffset? EventTime { get; set; }
        public DateTimeOffset? ServerTime { get; set; }

        public TraccarEventoAtributos? Attributes { get; set; }

        public DateTimeOffset? Hora => EventTime ?? ServerTime;
    }

    public class TraccarEventoAtributos
    {
        public string? Alarm { get; set; }           // hardBraking, hardAcceleration, hardCornering...
        public double? Speed { get; set; }           // nudos (en deviceOverspeed)
        public double? SpeedLimit { get; set; }      // nudos (en deviceOverspeed)
    }

    // GET api/positions?id=...
    public class TraccarPosicion
    {
        public long Id { get; set; }
        public double Speed { get; set; }            // nudos
    }
}
