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
            IReadOnlyList<LecturaCombustible> combustible)
        {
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

                switch (tipo)
                {
                    case "hardBraking": fila.Frenadas++; break;
                    case "hardAcceleration": fila.Aceleraciones++; break;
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

            return filas.Values
                .Where(f => f.Km > 0 || f.SegConduccion > 0 || f.Frenadas + f.Aceleraciones + f.Giros + f.Excesos > 0 || f.SegRalenti > 0)
                .OrderBy(f => f.CodigoIbutton)
                .ToList();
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
        private static decimal LitrosDelViaje(TraccarViaje v, IReadOnlyList<LecturaCombustible> lecturas)
        {
            long ini = v.StartTime.ToUnixTimeSeconds();
            long fin = v.EndTime.ToUnixTimeSeconds();
            decimal total = 0;

            for (int i = 1; i < lecturas.Count; i++)
            {
                var cur = lecturas[i];
                if (cur.Timestamp <= ini) continue;
                if (cur.Timestamp > fin) break;

                decimal delta = cur.Valor - lecturas[i - 1].Valor;
                if (delta > 0) total += delta;
            }
            return total;
        }
    }
}
