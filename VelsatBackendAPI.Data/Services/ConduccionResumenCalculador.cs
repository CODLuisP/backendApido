using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Reglas del PDF para armar el resumen de un día de UN vehículo con lo que devuelve Traccar.
    // Función pura: no toca la base de datos ni Traccar.
    public static class ConduccionResumenCalculador
    {
        public const string SinConductor = "";

        private const double NudosAKmh = 1.852;
        private const double ToleranciaExcesoKmh = 5;
        private const int SegundosAntiRepeticion = 10;

        public static List<ConduccionResumenFila> Calcular(
            string codusuario, DateTime fecha, string placa,
            double? metrosSummary,
            IReadOnlyList<TraccarViaje> viajes,
            IReadOnlyList<TraccarParada> paradas,
            IReadOnlyList<TraccarEvento> eventos,
            double? limiteVelocidadNudos,
            IReadOnlyList<LecturaCan> lecturas,
            IReadOnlyDictionary<long, double> velocidadPosicionNudos,
            ConduccionConfig config)
        {
            var combustible = lecturas.Where(l => l.Combustible != null).ToList();
            var rpm = lecturas.Where(l => l.Rpm != null).ToList();

            var filas = new Dictionary<string, ConduccionResumenFila>();

            ConduccionResumenFila Fila(string codigo)
            {
                if (!filas.TryGetValue(codigo, out var f))
                {
                    f = new ConduccionResumenFila { Fecha = fecha.Date, Codusuario = codusuario, Placa = placa, CodigoIbutton = codigo };
                    filas[codigo] = f;
                }
                return f;
            }

            var ordenados = viajes.OrderBy(v => v.StartTime).ToList();
            var metros = new Dictionary<string, double>();
            bool hayCombustible = combustible.Count > 0;
            var litros = new Dictionary<string, decimal>();

            // Viajes: conductor, km, tiempo de conducción y litros.
            foreach (var v in ordenados)
            {
                string codigo = Codigo(v.DriverUniqueId);
                var fila = Fila(codigo);
                metros[codigo] = metros.GetValueOrDefault(codigo) + v.Distance;
                fila.SegConduccion += (int)(v.Duration / 1000);

                if (hayCombustible)
                {
                    litros[codigo] = litros.GetValueOrDefault(codigo) + LitrosDelViaje(v, combustible);
                }
            }

            // Km: Summary manda para el total del vehículo. Lo que los viajes no cubren (ruido de GPS
            // con el bus detenido) se reparte entre los conductores identificados en proporción a sus km.
            double sumaViajes = metros.Values.Sum();
            double resto = Math.Max(0, (metrosSummary ?? sumaViajes) - sumaViajes);
            double metrosIdentificados = metros.Where(m => m.Key != SinConductor).Sum(m => m.Value);

            if (sumaViajes <= 0)
            {
                // Sin viajes con distancia: todo lo que mida Summary es de "Ningún conductor".
                if (resto > 0) Fila(SinConductor).Km = Math.Round((decimal)(resto / 1000.0), 2);
            }
            else
            {
                foreach (var (codigo, m) in metros)
                {
                    double extra = 0;
                    if (resto > 0)
                    {
                        extra = metrosIdentificados > 0
                            ? (codigo == SinConductor ? 0 : resto * m / metrosIdentificados)
                            : resto * m / sumaViajes;
                    }
                    Fila(codigo).Km = Math.Round((decimal)((m + extra) / 1000.0), 2);
                }
            }

            if (hayCombustible)
            {
                foreach (var (codigo, l) in litros)
                {
                    Fila(codigo).Litros = Math.Round(l / 10m, 2);   // el contador viene en litros x 10
                }
            }

            // Eventos: al conductor del viaje que contiene la hora; sin viaje, "Ningún conductor".
            var ultimo = new Dictionary<string, DateTimeOffset>();
            foreach (var e in eventos.OrderBy(e => e.Hora))
            {
                if (e.Hora is not { } hora) continue;

                string? tipo = TipoEvento(e, limiteVelocidadNudos);
                if (tipo == null) continue;

                // El mismo tipo repetido en menos de 10 s cuenta una sola vez.
                if (ultimo.TryGetValue(tipo, out var previo) && (hora - previo).TotalSeconds < SegundosAntiRepeticion) continue;
                ultimo[tipo] = hora;

                var viaje = ordenados.FirstOrDefault(v => v.StartTime <= hora && hora <= v.EndTime);
                var fila = Fila(Codigo(viaje?.DriverUniqueId));

                // Frenada y aceleración se separan por la velocidad de la posición del evento. Si no se
                // pudo obtener, cuenta como baja velocidad (queda en el total).
                bool alta = EsAltaVelocidad(e, velocidadPosicionNudos, config.VelAltaKmh);

                switch (tipo)
                {
                    case "hardBraking": fila.Frenadas++; if (alta) fila.FrenadasAlta++; break;
                    case "hardAcceleration": fila.Aceleraciones++; if (alta) fila.AceleracionesAlta++; break;
                    case "hardCornering": fila.Giros++; break;
                    case "deviceOverspeed": fila.Excesos++; break;
                }
            }

            // Paradas: se asignan al viaje anterior; ralentí = engineHours de la parada.
            foreach (var p in paradas)
            {
                if (p.EngineHours <= 0) continue;

                var anterior = ordenados.LastOrDefault(v => v.EndTime <= p.StartTime);
                Fila(Codigo(anterior?.DriverUniqueId)).SegRalenti += (int)(p.EngineHours / 1000);
            }

            // RPM: segundos con las revoluciones sobre el máximo, del conductor del viaje en curso.
            foreach (var (instante, segundos) in TramosRpmExceso(rpm, config.RpmMax, fecha))
            {
                var viaje = ordenados.FirstOrDefault(v => v.StartTime.ToUnixTimeSeconds() <= instante && instante <= v.EndTime.ToUnixTimeSeconds());
                Fila(Codigo(viaje?.DriverUniqueId)).SegRpmExceso += segundos;
            }

            return filas.Values
                .Where(f => f.Km > 0 || f.SegConduccion > 0 || f.Frenadas + f.Aceleraciones + f.Giros + f.Excesos > 0
                         || f.SegRalenti > 0 || f.SegRpmExceso > 0)
                .OrderBy(f => f.CodigoIbutton)
                .ToList();
        }

        private static bool EsAltaVelocidad(TraccarEvento e, IReadOnlyDictionary<long, double> velocidades, decimal umbralKmh) =>
            e.PositionId is { } id && velocidades.TryGetValue(id, out var nudos) && (decimal)(nudos * NudosAKmh) >= umbralKmh;

        // Entre dos lecturas seguidas con RPM sobre el máximo se cuenta el tiempo transcurrido, con un tope
        // por tramo para que un hueco sin datos no se cuente como exceso. Solo tramos que empiezan dentro del día.
        public const int MaxSegundosPorTramoRpm = 120;

        private static IEnumerable<(long Instante, int Segundos)> TramosRpmExceso(IReadOnlyList<LecturaCan> rpm, int maximo, DateTime fecha)
        {
            long inicioDia = new DateTimeOffset(fecha.Year, fecha.Month, fecha.Day, 0, 0, 0, TimeSpan.FromHours(-5)).ToUnixTimeSeconds();
            long finDia = inicioDia + 86400;

            for (int i = 0; i + 1 < rpm.Count; i++)
            {
                var actual = rpm[i];
                if (actual.Timestamp < inicioDia || actual.Timestamp >= finDia) continue;
                if (actual.Rpm <= maximo) continue;

                long dt = rpm[i + 1].Timestamp - actual.Timestamp;
                if (dt <= 0) continue;

                yield return (actual.Timestamp, (int)Math.Min(dt, MaxSegundosPorTramoRpm));
            }
        }

        private static string Codigo(string? driverUniqueId) =>
            string.IsNullOrWhiteSpace(driverUniqueId) ? SinConductor : driverUniqueId.Trim().ToUpperInvariant();

        // Devuelve el tipo que se cuenta, o null si el evento no cuenta.
        private static string? TipoEvento(TraccarEvento e, double? limiteEquipoNudos)
        {
            if (e.Type == "alarm")
            {
                return e.Attributes?.Alarm is "hardBraking" or "hardAcceleration" or "hardCornering"
                    ? e.Attributes.Alarm : null;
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

        // Suma los aumentos del contador entre lecturas durante el viaje (ignora reinicios del contador).
        private static decimal LitrosDelViaje(TraccarViaje v, IReadOnlyList<LecturaCan> lecturas)
        {
            long ini = v.StartTime.ToUnixTimeSeconds();
            long fin = v.EndTime.ToUnixTimeSeconds();
            decimal total = 0;

            for (int i = 1; i < lecturas.Count; i++)
            {
                var cur = lecturas[i];
                if (cur.Timestamp <= ini) continue;
                if (cur.Timestamp > fin) break;

                decimal delta = cur.Combustible!.Value - lecturas[i - 1].Combustible!.Value;
                if (delta > 0) total += delta;
            }
            return total;
        }
    }
}
