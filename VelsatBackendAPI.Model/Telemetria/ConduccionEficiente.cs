namespace VelsatBackendAPI.Model.Telemetria
{
    // Rango de fechas ya resuelto, en hora de Perú (UTC-5). El resumen se guarda por día, así que
    // la consulta usa solo la parte de fecha de Desde y Hasta.
    public class PeriodoConduccion
    {
        public string Tipo { get; set; } = "hoy";
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public long DesdeUnix { get; set; }
        public long HastaUnix { get; set; }
    }

    // Columnas numéricas de la pantalla, iguales para vehículos y conductores.
    public class ConduccionMetricas
    {
        // 0 a 10, un decimal. null si en el período hubo menos de 10 km (no alcanza para puntuar).
        public decimal? Puntos { get; set; }

        public decimal Km { get; set; }

        // Segundos. El front lo muestra como hh:mm.
        public int TiempoConduccionSeg { get; set; }

        // km por galón. null si no hay datos de combustible.
        public decimal? ConsumoMedioKmGal { get; set; }

        // Los totales incluyen los de alta velocidad: frenadas = frenadasBaja + frenadasAlta.
        public int Frenadas { get; set; }
        public int FrenadasBaja { get; set; }
        public int FrenadasAlta { get; set; }
        public int Aceleraciones { get; set; }
        public int AceleracionesBaja { get; set; }
        public int AceleracionesAlta { get; set; }
        public int Giros { get; set; }
        public int Excesos { get; set; }

        // Segundos con las RPM por encima del máximo configurado.
        public int RpmExcesoSeg { get; set; }

        // Segundos de ralentí. Poco fiable mientras la ignición no esté conectada en los equipos.
        public int RalentiSeg { get; set; }

        // Segundos de ralentí en paradas de más de 5 minutos seguidos (cada parada se cuenta completa).
        public int RalentiExcesivoSeg { get; set; }

        // Excesos de velocidad + alarmas del equipo que no son de conducción (no incluye frenadas, aceleraciones ni giros).
        public int Alarmas { get; set; }

        // Nota de 0 a 10 de cada columna de la vista detallada, para el color de la barra.
        public NotasConduccion Notas { get; set; } = new();

        // Galones consumidos (io83). null si no hay datos de combustible.
        public decimal? ConsumoTotalGal { get; set; }

        // km/h: km ÷ tiempo de conducción. null si no hubo conducción.
        public decimal? VelocidadPromedioKmh { get; set; }

        // % del tiempo de conducción con las RPM dentro del máximo (100 = sin exceso). null si no hubo conducción.
        public decimal? BajoRpmMaxPct { get; set; }

        // ralentí ÷ (ralentí + tiempo de conducción), en %: de 0 a 100. null si no hubo ninguno de los dos.
        public decimal? RalentiPct { get; set; }
    }

    // Nota de 1 (mal) a 10 (bien) por columna. Eventos: según cuántos hubo por cada 100 km
    // (null con menos de los km mínimos). Tiempos: según el % del tiempo de conducción (null sin conducción).
    public class NotasConduccion
    {
        public int? AceleracionesBaja { get; set; }
        public int? AceleracionesAlta { get; set; }
        public int? FrenadasBaja { get; set; }
        public int? FrenadasAlta { get; set; }
        public int? Giros { get; set; }
        public int? Excesos { get; set; }
        public int? Alarmas { get; set; }
        public int? RalentiExcesivo { get; set; }
        public int? RpmExceso { get; set; }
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

    public class ConduccionVehiculo : ConduccionMetricas
    {
        public string Placa { get; set; } = "";

        public List<ConduccionConductor> Conductores { get; set; } = new();

        // true si hubo actividad sin conductor identificado, o si el vehículo no tuvo actividad en el período.
        public bool SinConductor { get; set; }
    }

    // Fila de la vista "Clasificar por conductores".
    public class ConduccionConductorResumen : ConduccionMetricas
    {
        public int? Id { get; set; }
        public string CodigoIbutton { get; set; } = "";
        public string? Nombre { get; set; }
        public bool Registrado { get; set; }

        // true en la fila "Ningún conductor" (actividad sin iButton).
        public bool SinConductor { get; set; }

        public List<string> Placas { get; set; } = new();
    }

    public class ConduccionVehiculosResponse
    {
        public PeriodoConduccion Periodo { get; set; } = new();
        public List<ConduccionVehiculo> Vehiculos { get; set; } = new();
    }

    public class ConduccionConductoresResponse
    {
        public PeriodoConduccion Periodo { get; set; } = new();
        public List<ConduccionConductorResumen> Conductores { get; set; } = new();
    }

    // Totales de un (placa, conductor) en el período. Uso interno entre el cálculo y la respuesta.
    public class ConduccionAcumulado
    {
        public string Dia { get; set; } = "";        // yyyy-MM-dd; solo cuando se calcula por día
        public string Placa { get; set; } = "";
        public string CodigoIbutton { get; set; } = "";
        public decimal Km { get; set; }
        public decimal KmConLitros { get; set; }     // km de los tramos que sí tienen dato de combustible
        public decimal Litros { get; set; }
        public int SegConduccion { get; set; }
        public int Frenadas { get; set; }
        public int FrenadasAlta { get; set; }
        public int Aceleraciones { get; set; }
        public int AceleracionesAlta { get; set; }
        public int Giros { get; set; }
        public int Excesos { get; set; }
        public int SegRalenti { get; set; }
        public int SegRalentiExcesivo { get; set; }
        public int SegRpmExceso { get; set; }
        public int OtrasAlarmas { get; set; }        // alarmas del equipo que no son frenada, aceleración, giro ni exceso
    }

    // Un registro de eventdata (o de una tabla depurada) con lo que necesita el cálculo.
    public class RegistroConduccion
    {
        public string Placa { get; set; } = "";
        public long Timestamp { get; set; }           // Unix, UTC
        public double? SpeedKph { get; set; }         // velocidad GPS
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public long? Odometro { get; set; }           // io87, odómetro del tablero (CAN), en metros
        public bool? Ignicion { get; set; }
        public long? Combustible { get; set; }        // io83, litros x 10
        public long? Rpm { get; set; }                // io85
        public string? Conductor { get; set; }        // attributes.driverUniqueId
    }

    public class ConductorRegistrado
    {
        public int Id { get; set; }
        public string CodigoIbutton { get; set; } = "";
        public string? Nombres { get; set; }
        public string? Apellidos { get; set; }
    }

    // Puntos que se descuentan por cada evento cada 100 km (se parte de 10). Una fila por cuenta
    // en conduccion_config; sin fila se usan estos valores.
    public class ConduccionConfig
    {
        public decimal PtsFrenada { get; set; } = 1.00m;
        public decimal PtsAceleracion { get; set; } = 0.50m;
        public decimal PtsGiro { get; set; } = 0.75m;
        public decimal PtsExceso { get; set; } = 1.00m;

        // Desde esta velocidad (km/h) una frenada o aceleración brusca cuenta como "a alta velocidad".
        public decimal VelAltaKmh { get; set; } = 50;

        // Por encima de estas RPM se acumula tiempo de "exceso de revoluciones".
        public int RpmMax { get; set; } = 2500;

        // Con menos km que esto en el período no se calcula puntaje.
        public decimal KmMinimo { get; set; } = 10;
    }

    // Un registro con los datos de combustible, tal como llega del equipo.
    public class RegistroCombustible
    {
        public long Timestamp { get; set; }           // Unix, UTC
        public double? SpeedKph { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public long? Odometro { get; set; }           // io87, metros
        public long? Combustible { get; set; }        // io83, litros x 10 (contador acumulado)
        public long? NivelTanque { get; set; }        // io89, % del tanque
        public long? Rpm { get; set; }                // io85
    }

    // Un punto del gráfico de combustible: uno por registro del equipo.
    public class CombustiblePunto
    {
        public int Item { get; set; }
        public string Fecha { get; set; } = "";       // dd/MM/yyyy, hora de Perú
        public string Hora { get; set; } = "";        // HH:mm:ss, hora de Perú
        public long Timestamp { get; set; }           // Unix, UTC
        public double? SpeedKph { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public int? Rpm { get; set; }

        // Contador de combustible del motor en litros (io83 / 10). Solo sube.
        public decimal? ContadorLitros { get; set; }

        // Litros consumidos desde el registro anterior con dato de combustible.
        public decimal LitrosTramo { get; set; }

        // Litros consumidos desde el inicio del rango consultado.
        public decimal LitrosAcumulados { get; set; }

        // Nivel del tanque en porcentaje (io89); null si el registro no lo trae.
        public int? NivelTanquePct { get; set; }
    }

    public class CombustibleResumen
    {
        public int Registros { get; set; }
        public decimal Litros { get; set; }
        public decimal Km { get; set; }

        // km por galón; null si no hay litros o km.
        public decimal? KmPorGalon { get; set; }
        public int? NivelInicialPct { get; set; }
        public int? NivelFinalPct { get; set; }
    }

    public class CombustibleReporte
    {
        public string? Mensaje { get; set; }
        public CombustibleResumen Resumen { get; set; } = new();
        public List<CombustiblePunto> Puntos { get; set; } = new();
    }

    // Un registro con lo necesario para el reporte de ignición.
    public class RegistroIgnicion
    {
        public long Timestamp { get; set; }           // Unix, UTC
        public bool? Ignicion { get; set; }           // columna ignition
        public double? SpeedKph { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public long? Rpm { get; set; }                // io85
    }

    // Un punto del gráfico: uno por registro del equipo.
    public class IgnicionPunto
    {
        public int Item { get; set; }
        public string Fecha { get; set; } = "";       // dd/MM/yyyy, hora de Perú
        public string Hora { get; set; } = "";        // HH:mm:ss, hora de Perú
        public long Timestamp { get; set; }           // Unix, UTC

        // 1 = encendido, 0 = apagado, null = el equipo no envió el dato.
        public int? Ignicion { get; set; }
        public double? SpeedKph { get; set; }
        public int? Rpm { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
    }

    // Tramo continuo en un mismo estado, para pintar la línea de tiempo y la tabla.
    public class IgnicionPeriodo
    {
        public string Estado { get; set; } = "";      // "encendido", "apagado" o "sin_dato"
        public string Desde { get; set; } = "";       // dd/MM/yyyy HH:mm:ss, hora de Perú
        public string Hasta { get; set; } = "";
        public long DesdeUnix { get; set; }
        public long HastaUnix { get; set; }
        public long DuracionSeg { get; set; }
    }

    public class IgnicionResumen
    {
        public int Registros { get; set; }
        public long EncendidoSeg { get; set; }
        public long ApagadoSeg { get; set; }
        public long SinDatoSeg { get; set; }

        // Encendido, detenido (menos de 2 km/h) y con RPM mayor que 0. Incluido en EncendidoSeg.
        public long RalentiSeg { get; set; }

        // Cuántas veces pasó de apagado a encendido dentro del rango.
        public int VecesEncendido { get; set; }
    }

    public class IgnicionReporte
    {
        public string? Mensaje { get; set; }
        public IgnicionResumen Resumen { get; set; } = new();
        public List<IgnicionPeriodo> Periodos { get; set; } = new();
        public List<IgnicionPunto> Puntos { get; set; } = new();
    }

    // Un registro con lo necesario para armar los viajes.
    public class RegistroViaje
    {
        public long Timestamp { get; set; }           // Unix, UTC
        public bool? Ignicion { get; set; }
        public double? SpeedKph { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Address { get; set; }
        public double? OdometroGpsKm { get; set; }    // columna odometerKM
        public long? Odometro { get; set; }           // io87, odómetro del tablero (CAN), en metros
        public string? Conductor { get; set; }        // attributes.driverUniqueId
    }

    public class Viaje
    {
        public int Item { get; set; }

        public string HoraSalida { get; set; } = "";      // dd/MM/yyyy HH:mm:ss, hora de Perú
        public long SalidaUnix { get; set; }
        public string? Salida { get; set; }               // geocerca o, si no está en ninguna, dirección
        public double? SalidaLat { get; set; }
        public double? SalidaLon { get; set; }

        public string HoraLlegada { get; set; } = "";
        public long LlegadaUnix { get; set; }
        public string? Llegada { get; set; }
        public double? LlegadaLat { get; set; }
        public double? LlegadaLon { get; set; }

        public string? Conductor { get; set; }            // nombre, o el código si no está registrado; null = ninguno
        public string CodigoIbutton { get; set; } = "";

        public decimal Kilometraje { get; set; }          // CANbus; si no hay dato, GPS
        public long DuracionSeg { get; set; }
        public long? ParadaSeg { get; set; }              // hasta la siguiente salida; null en el último viaje
        public decimal? KilometrosAlLlegar { get; set; }  // lectura del odómetro del tablero, en km
        public decimal? KilometrajeCanbus { get; set; }
        public decimal? KilometrajeGps { get; set; }
    }

    public class ViajesTotales
    {
        public int Viajes { get; set; }
        public decimal Kilometraje { get; set; }
        public decimal KilometrajeCanbus { get; set; }
        public decimal KilometrajeGps { get; set; }
        public long DuracionSeg { get; set; }
        public long ParadaSeg { get; set; }
    }

    public class ViajesReporte
    {
        public string? Mensaje { get; set; }
        public ViajesTotales Totales { get; set; } = new();
        public List<Viaje> Viajes { get; set; } = new();
    }

    // Un evento que descuenta puntos (o suma en alarmas), con el lugar donde ocurrió.
    public class EventoConduccion
    {
        public string Placa { get; set; } = "";

        // frenada | aceleracion | giro | exceso | alarma
        public string Tipo { get; set; } = "";

        // Solo en tipo "alarma": la alarma del equipo (ej. powerCut, sos).
        public string? Alarma { get; set; }

        // Frenada o aceleración a velocidad alta (la misma regla que separa "alta" y "baja" en los totales).
        public bool Alta { get; set; }

        public string Hora { get; set; } = "";        // dd/MM/yyyy HH:mm:ss, hora de Perú
        public long HoraUnix { get; set; }

        // null si no hay un registro de posición a menos de 60 s del evento.
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public double? VelocidadKmh { get; set; }

        public string CodigoIbutton { get; set; } = "";
        public int? ConductorId { get; set; }
        public string? Conductor { get; set; }        // nombre; null si no hay conductor o no está registrado
        public bool ConductorRegistrado { get; set; }
    }

    public class ConduccionEventosResponse
    {
        public PeriodoConduccion Periodo { get; set; } = new();
        public int Total { get; set; }
        public int SinUbicacion { get; set; }         // eventos que no se pueden dibujar en el mapa
        public List<EventoConduccion> Eventos { get; set; } = new();
    }

    // Un registro de posición para ubicar eventos de Traccar.
    public class RegistroPosicion
    {
        public long Timestamp { get; set; }           // Unix, UTC
        public double? SpeedKph { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Address { get; set; }
    }

    public class PosicionEventoEntrada
    {
        public long? PositionId { get; set; }
        public string? Hora { get; set; }             // eventTime, ISO en UTC
    }

    public class PosicionesEventosSolicitud
    {
        public string? Codusuario { get; set; }
        public string? Placa { get; set; }
        public List<PosicionEventoEntrada>? Eventos { get; set; }
    }

    public class PosicionEventoRespuesta
    {
        public long? PositionId { get; set; }
        public string? Hora { get; set; }
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public double? VelocidadKmh { get; set; }
        public string? Direccion { get; set; }
        public int? DiferenciaSeg { get; set; }       // segundos entre el evento y el registro encontrado
    }
}
