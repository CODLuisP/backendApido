using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Calcula los totales de UN vehículo en un rango, a partir de sus registros en bruto (eventdata y
    // tablas depuradas) y de los eventos de Traccar. Función pura: no toca la base de datos ni Traccar.
    //
    // Se recorren los registros en orden y cada tramo (de un registro al siguiente) se asigna al
    // conductor del registro inicial: Traccar repite el último iButton leído en cada registro.
    public static class ConduccionCalculador
    {
        public const string SinConductor = "";

        // Desde esta velocidad (km/h) la unidad está "en movimiento".
        public const double VelocidadMovimientoKmh = 2;

        // Un tramo más largo es un hueco sin datos: no suma tiempo de conducción, ralentí ni RPM.
        public const int MaxSegundosTramo = 120;

        // Un salto de odómetro imposible (más rápido que esto) se descarta como dato erróneo.
        private const double MaxVelocidadOdometroKmh = 200;

        // Para tomar la velocidad de un evento, el registro más cercano debe estar a este máximo.
        private const int MaxSegundosVelocidadEvento = 60;

        // Un ralentí continuo más largo que esto es "ralentí excesivo" (se cuenta completo).
        public const int MinSegundosRalentiExcesivo = 300;

        private const double NudosAKmh = 1.852;
        private const double ToleranciaExcesoKmh = 5;
        private const int SegundosAntiRepeticion = 10;

        public static List<ConduccionAcumulado> Calcular(
            string placa,
            IReadOnlyList<RegistroConduccion> registros,
            IReadOnlyList<TraccarEvento> eventos,
            double? limiteVelocidadNudos,
            ConduccionConfig config,
            List<EventoConduccion>? eventosSalida = null,
            bool porDia = false)
        {
            var filas = new Dictionary<string, ConduccionAcumulado>();
            var metros = new Dictionary<string, double>();
            var metrosConLitros = new Dictionary<string, double>();
            var combustible = new Dictionary<string, long>();
            var conCombustible = new HashSet<string>();

            // Con porDia, cada fila es de un (día, conductor): la clave lleva delante el día en hora de Perú.
            // Cada tramo pertenece al día en que empieza, así la suma de los días coincide con el total.
            string Clave(long unix, string codigo) => porDia
                ? DateTimeOffset.FromUnixTimeSeconds(unix).ToOffset(TimeSpan.FromHours(-5)).ToString("yyyy-MM-dd") + "|" + codigo
                : codigo;

            ConduccionAcumulado Fila(string clave)
            {
                if (!filas.TryGetValue(clave, out var f))
                {
                    f = new ConduccionAcumulado
                    {
                        Placa = placa,
                        Dia = porDia ? clave[..10] : "",
                        CodigoIbutton = porDia ? clave[11..] : clave
                    };
                    filas[clave] = f;
                }
                return f;
            }

            var lista = registros.OrderBy(r => r.Timestamp).ToList();

            // Ralentí en curso: tramos seguidos con la unidad detenida y el motor encendido.
            var ralenti = new List<(string Codigo, int Seg)>();
            void CerrarRalenti()
            {
                if (ralenti.Sum(r => r.Seg) > MinSegundosRalentiExcesivo)
                {
                    foreach (var (c, seg) in ralenti) Fila(c).SegRalentiExcesivo += seg;
                }
                ralenti.Clear();
            }

            for (int i = 0; i + 1 < lista.Count; i++)
            {
                var a = lista[i];
                var b = lista[i + 1];
                long dt = b.Timestamp - a.Timestamp;
                if (dt <= 0) continue;

                string codigo = Clave(a.Timestamp, Codigo(a.Conductor));

                // Km: lo que avanza el odómetro del tablero (io87). Al ser un acumulado, cuenta aunque haya hueco.
                double tramo = 0;
                if (a.Odometro is { } oa && b.Odometro is { } ob && ob > oa)
                {
                    double d = ob - oa;
                    if (d / dt * 3.6 <= MaxVelocidadOdometroKmh)
                    {
                        tramo = d;
                        metros[codigo] = metros.GetValueOrDefault(codigo) + d;
                    }
                }

                // Combustible: aumentos del contador (io83). Se ignoran los reinicios.
                if (a.Combustible is { } ca && b.Combustible is { } cb)
                {
                    conCombustible.Add(codigo);
                    if (cb > ca) combustible[codigo] = combustible.GetValueOrDefault(codigo) + (cb - ca);
                    metrosConLitros[codigo] = metrosConLitros.GetValueOrDefault(codigo) + tramo;
                }

                if (dt > MaxSegundosTramo)
                {
                    CerrarRalenti();
                    Fila(codigo);
                    continue;
                }

                var fila = Fila(codigo);
                bool enMovimiento = (a.SpeedKph ?? 0) >= VelocidadMovimientoKmh;

                if (enMovimiento) fila.SegConduccion += (int)dt;

                // Ralentí: motor encendido (ignición y RPM > 0) con la unidad detenida.
                if (!enMovimiento && a.Ignicion == true && (a.Rpm ?? 0) > 0)
                {
                    fila.SegRalenti += (int)dt;
                    ralenti.Add((codigo, (int)dt));
                }
                else
                {
                    CerrarRalenti();
                }

                if ((a.Rpm ?? 0) > config.RpmMax) fila.SegRpmExceso += (int)dt;
            }

            CerrarRalenti();

            foreach (var (codigo, m) in metros)
            {
                Fila(codigo).Km = Math.Round((decimal)(m / 1000.0), 2);
            }

            foreach (var codigo in conCombustible)
            {
                var fila = Fila(codigo);
                fila.Litros = Math.Round(combustible.GetValueOrDefault(codigo) / 10m, 2);
                fila.KmConLitros = Math.Round((decimal)(metrosConLitros.GetValueOrDefault(codigo) / 1000.0), 2);
            }

            // Eventos de Traccar: el conductor y la velocidad salen del registro más cercano a la hora del evento.
            var tiempos = lista.Select(r => r.Timestamp).ToArray();
            var ultimo = new Dictionary<string, DateTimeOffset>();

            foreach (var e in eventos.OrderBy(e => e.Hora))
            {
                if (e.Hora is not { } hora) continue;

                string? tipo = TipoEvento(e, limiteVelocidadNudos);
                if (tipo == null) continue;

                // El mismo tipo repetido en menos de 10 s cuenta una sola vez.
                if (ultimo.TryGetValue(tipo, out var previo) && (hora - previo).TotalSeconds < SegundosAntiRepeticion) continue;
                ultimo[tipo] = hora;

                long t = hora.ToUnixTimeSeconds();
                var anterior = RegistroAnterior(lista, tiempos, t);
                var cercano = RegistroCercano(lista, tiempos, t);

                var fila = Fila(Clave(t, Codigo((anterior ?? cercano)?.Conductor)));

                // Sin velocidad cercana, la frenada o aceleración cuenta como de baja velocidad.
                bool alta = cercano?.SpeedKph is { } v && (decimal)v >= config.VelAltaKmh;

                switch (tipo)
                {
                    case "hardBraking": fila.Frenadas++; if (alta) fila.FrenadasAlta++; break;
                    case "hardAcceleration": fila.Aceleraciones++; if (alta) fila.AceleracionesAlta++; break;
                    case "hardCornering": fila.Giros++; break;
                    case "deviceOverspeed": fila.Excesos++; break;
                    default: fila.OtrasAlarmas++; break;   // "alarm:<tipo>"
                }

                eventosSalida?.Add(new EventoConduccion
                {
                    Placa = placa,
                    Tipo = tipo switch
                    {
                        "hardBraking" => "frenada",
                        "hardAcceleration" => "aceleracion",
                        "hardCornering" => "giro",
                        "deviceOverspeed" => "exceso",
                        _ => "alarma"
                    },
                    Alarma = tipo.StartsWith("alarm:") ? tipo["alarm:".Length..] : null,
                    Alta = alta && tipo is "hardBraking" or "hardAcceleration",
                    HoraUnix = t,
                    Hora = DateTimeOffset.FromUnixTimeSeconds(t).ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy HH:mm:ss"),
                    Latitud = cercano?.Latitude,
                    Longitud = cercano?.Longitude,
                    VelocidadKmh = cercano?.SpeedKph is { } vel ? Math.Round(vel, 1) : null,
                    CodigoIbutton = fila.CodigoIbutton
                });
            }

            return filas.Values
                .Where(f => f.Km > 0 || f.SegConduccion > 0 || f.SegRalenti > 0 || f.SegRpmExceso > 0 || f.Litros > 0
                         || f.Frenadas + f.Aceleraciones + f.Giros + f.Excesos + f.OtrasAlarmas > 0)
                .OrderBy(f => f.CodigoIbutton)
                .ToList();
        }

        // Traccar no escribe la clave sin llave; el equipo puede mandar ceros al soltarla.
        public static string Codigo(string? driverUniqueId)
        {
            string c = (driverUniqueId ?? "").Trim();
            return c.Length == 0 || c.Trim('0').Length == 0 || c.Equals("null", StringComparison.OrdinalIgnoreCase)
                ? SinConductor
                : c.ToUpperInvariant();
        }

        // Último registro en o antes de t.
        private static RegistroConduccion? RegistroAnterior(List<RegistroConduccion> lista, long[] tiempos, long t)
        {
            int i = Array.BinarySearch(tiempos, t);
            if (i < 0) i = ~i - 1;
            return i >= 0 ? lista[i] : null;
        }

        // Registro más cercano a t, si está a menos de MaxSegundosVelocidadEvento.
        private static RegistroConduccion? RegistroCercano(List<RegistroConduccion> lista, long[] tiempos, long t)
        {
            if (lista.Count == 0) return null;

            int i = Array.BinarySearch(tiempos, t);
            if (i >= 0) return lista[i];

            int siguiente = ~i;
            RegistroConduccion? mejor = null;
            long mejorDif = long.MaxValue;

            foreach (int k in new[] { siguiente - 1, siguiente })
            {
                if (k < 0 || k >= lista.Count) continue;
                long dif = Math.Abs(tiempos[k] - t);
                if (dif < mejorDif) { mejor = lista[k]; mejorDif = dif; }
            }

            return mejorDif <= MaxSegundosVelocidadEvento ? mejor : null;
        }

        // Devuelve el tipo que se cuenta, o null si el evento no cuenta.
        private static string? TipoEvento(TraccarEvento e, double? limiteEquipoNudos)
        {
            if (e.Type == "alarm")
            {
                string? alarma = e.Attributes?.Alarm;
                if (string.IsNullOrWhiteSpace(alarma)) return null;
                if (alarma is "hardBraking" or "hardAcceleration" or "hardCornering") return alarma;

                // El exceso de velocidad ya se cuenta con deviceOverspeed: no se repite como alarma.
                if (alarma == "overspeed") return null;

                // Cualquier otra alarma del equipo (corte de energía, SOS, etc.) suma en "alarmas".
                return "alarm:" + alarma;
            }

            if (e.Type == "deviceOverspeed")
            {
                double? limite = e.Attributes?.SpeedLimit ?? limiteEquipoNudos;
                double? velocidad = e.Attributes?.Speed;

                // Solo cuenta si se pasa del límite por más de 5 km/h. Sin datos para comparar, se cuenta.
                if (limite != null && velocidad != null &&
                    (velocidad.Value - limite.Value) * NudosAKmh <= ToleranciaExcesoKmh) return null;

                return "deviceOverspeed";
            }

            return null;
        }
    }
}
