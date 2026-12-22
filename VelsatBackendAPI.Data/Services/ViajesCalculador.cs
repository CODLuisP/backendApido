using System.Globalization;
using System.Text.RegularExpressions;
using VelsatBackendAPI.Model;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Arma los viajes de una placa a partir de sus registros. Función pura.
    //
    // Un viaje empieza cuando la unidad se mueve y termina cuando se apaga el motor (ignición), lleva detenida
    // más de 5 minutos o cambia el conductor. Sin dato de ignición valen las otras dos reglas.
    public static class ViajesCalculador
    {
        public const int MaxSegundosDetenido = 300;
        public const int MargenSegundos = 12 * 3600;

        // Menos desplazamiento que esto es una maniobra (o ruido del GPS), no un viaje. Mismo mínimo que usa Traccar.
        private const double MinKmViaje = 0.5;

        // Para tomar el punto de salida o llegada del registro detenido vecino.
        private const int MaxSegundosVecino = 120;
        private const double MaxVelocidadOdometroKmh = 200;

        private static readonly TimeSpan OffsetPeru = TimeSpan.FromHours(-5);

        public static ViajesReporte Calcular(
            IReadOnlyList<RegistroViaje> registros,
            IReadOnlyList<Geocercas> geocercas,
            IReadOnlyDictionary<string, ConductorRegistrado> registrados,
            long desdeUnix, long hastaUnix)
        {
            var areas = geocercas.Select(Area.Leer).Where(a => a != null).Select(a => a!).ToList();

            // Índices de los registros en movimiento que forman cada viaje.
            var tramos = new List<(int Primero, int Ultimo, string Codigo)>();

            // Se apagó el motor desde el último movimiento. Con la unidad en movimiento se ignora (lectura suelta).
            bool apagada = false;

            for (int i = 0; i < registros.Count; i++)
            {
                var r = registros[i];
                if ((r.SpeedKph ?? 0) < ConduccionCalculador.VelocidadMovimientoKmh)
                {
                    apagada |= r.Ignicion == false;
                    continue;
                }

                string codigo = ConduccionCalculador.Codigo(r.Conductor);

                if (tramos.Count > 0)
                {
                    var t = tramos[^1];
                    if (!apagada && t.Codigo == codigo && r.Timestamp - registros[t.Ultimo].Timestamp <= MaxSegundosDetenido)
                    {
                        tramos[^1] = (t.Primero, i, codigo);
                        apagada = false;
                        continue;
                    }
                }

                tramos.Add((i, i, codigo));
                apagada = false;
            }

            var viajes = new List<Viaje>();

            foreach (var (primero, ultimo, codigo) in tramos)
            {
                // Se suma el registro detenido justo antes y justo después, si están pegados y son del mismo conductor.
                int ini = Vecino(registros, primero, primero - 1, codigo);
                int fin = Vecino(registros, ultimo, ultimo + 1, codigo);

                var salida = registros[ini];
                var llegada = registros[fin];

                decimal? can = Recorrido(registros, ini, fin, r => r.Odometro is { } o ? o / 1000.0 : null);
                decimal? gps = Recorrido(registros, ini, fin, r => r.OdometroGpsKm);
                if ((double)Math.Max(can ?? 0, gps ?? 0) < MinKmViaje) continue;

                long? odometro = null;
                for (int i = fin; i >= ini && odometro == null; i--) odometro = registros[i].Odometro;

                viajes.Add(new Viaje
                {
                    HoraSalida = Texto(salida.Timestamp),
                    SalidaUnix = salida.Timestamp,
                    Salida = Lugar(salida, areas),
                    SalidaLat = salida.Latitude,
                    SalidaLon = salida.Longitude,
                    HoraLlegada = Texto(llegada.Timestamp),
                    LlegadaUnix = llegada.Timestamp,
                    Llegada = Lugar(llegada, areas),
                    LlegadaLat = llegada.Latitude,
                    LlegadaLon = llegada.Longitude,
                    CodigoIbutton = codigo,
                    Conductor = NombreConductor(codigo, registrados),
                    Kilometraje = can ?? gps ?? 0,
                    DuracionSeg = llegada.Timestamp - salida.Timestamp,
                    KilometrosAlLlegar = odometro is { } m ? Math.Round(m / 1000m, 2) : null,
                    KilometrajeCanbus = can,
                    KilometrajeGps = gps
                });
            }

            // La parada se calcula con todos los viajes leídos; después se quedan solo los que tocan el rango.
            for (int i = 0; i + 1 < viajes.Count; i++)
            {
                viajes[i].ParadaSeg = Math.Max(0, viajes[i + 1].SalidaUnix - viajes[i].LlegadaUnix);
            }

            var reporte = new ViajesReporte
            {
                Viajes = viajes.Where(v => v.LlegadaUnix >= desdeUnix && v.SalidaUnix <= hastaUnix).ToList()
            };

            for (int i = 0; i < reporte.Viajes.Count; i++) reporte.Viajes[i].Item = i + 1;

            var totales = reporte.Totales;
            totales.Viajes = reporte.Viajes.Count;
            totales.Kilometraje = reporte.Viajes.Sum(v => v.Kilometraje);
            totales.KilometrajeCanbus = reporte.Viajes.Sum(v => v.KilometrajeCanbus ?? 0);
            totales.KilometrajeGps = reporte.Viajes.Sum(v => v.KilometrajeGps ?? 0);
            totales.DuracionSeg = reporte.Viajes.Sum(v => v.DuracionSeg);
            totales.ParadaSeg = reporte.Viajes.Sum(v => v.ParadaSeg ?? 0);

            return reporte;
        }

        private static int Vecino(IReadOnlyList<RegistroViaje> lista, int actual, int vecino, string codigo)
        {
            if (vecino < 0 || vecino >= lista.Count) return actual;

            var v = lista[vecino];
            bool sirve = (v.SpeedKph ?? 0) < ConduccionCalculador.VelocidadMovimientoKmh
                      && Math.Abs(v.Timestamp - lista[actual].Timestamp) <= MaxSegundosVecino
                      && ConduccionCalculador.Codigo(v.Conductor) == codigo;

            return sirve ? vecino : actual;
        }

        // Km recorridos según un odómetro: suma de los avances, sin saltos imposibles. null si no hay lecturas.
        private static decimal? Recorrido(IReadOnlyList<RegistroViaje> lista, int ini, int fin, Func<RegistroViaje, double?> odometroKm)
        {
            double? previo = null;
            long previoHora = 0;
            double km = 0;

            for (int i = ini; i <= fin; i++)
            {
                if (odometroKm(lista[i]) is not { } valor || valor <= 0) continue;

                if (previo is { } p && valor > p)
                {
                    long dt = lista[i].Timestamp - previoHora;
                    if (dt > 0 && (valor - p) / dt * 3600 <= MaxVelocidadOdometroKmh) km += valor - p;
                }

                previo = valor;
                previoHora = lista[i].Timestamp;
            }

            return previo == null ? null : Math.Round((decimal)km, 2);
        }

        private static string? Lugar(RegistroViaje r, List<Area> areas)
        {
            if (r.Latitude is { } lat && r.Longitude is { } lon)
            {
                var area = areas.FirstOrDefault(a => a.Contiene(lat, lon));
                if (area != null) return area.Nombre;
            }

            return string.IsNullOrWhiteSpace(r.Address) ? null : r.Address;
        }

        private static string? NombreConductor(string codigo, IReadOnlyDictionary<string, ConductorRegistrado> registrados)
        {
            if (codigo == ConduccionCalculador.SinConductor) return null;

            return registrados.TryGetValue(codigo, out var c) ? $"{c.Nombres} {c.Apellidos}".Trim() : codigo;
        }

        private static string Texto(long unix) =>
            DateTimeOffset.FromUnixTimeSeconds(unix).ToOffset(OffsetPeru).ToString("dd/MM/yyyy HH:mm:ss");

        // Geocerca de la tabla geocercas. Acepta "POLYGON ((a b, ...))" y "CIRCLE (a b, radio_en_metros)".
        private class Area
        {
            private static readonly Regex Numero = new(@"-?\d+(\.\d+)?", RegexOptions.Compiled);

            public string Nombre { get; private init; } = "";
            private List<(double Lat, double Lon)> Puntos { get; init; } = new();
            private double? Radio { get; init; }

            public static Area? Leer(Geocercas g)
            {
                string wkt = (g.AreaWkt ?? "").Trim().ToUpperInvariant();
                bool circulo = wkt.StartsWith("CIRCLE");
                if (!circulo && !wkt.StartsWith("POLYGON")) return null;

                var n = Numero.Matches(wkt).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
                if (circulo ? n.Count < 3 : n.Count < 6) return null;

                var puntos = new List<(double, double)>();
                int pares = circulo ? 1 : n.Count / 2;
                for (int i = 0; i < pares; i++)
                {
                    double a = n[2 * i], b = n[2 * i + 1];
                    // En Perú la longitud (-68 a -82) se distingue de la latitud (0 a -19) por su tamaño.
                    puntos.Add(Math.Abs(a) > Math.Abs(b) ? (b, a) : (a, b));
                }

                return new Area { Nombre = g.Nombre, Puntos = puntos, Radio = circulo ? n[2] : null };
            }

            public bool Contiene(double lat, double lon)
            {
                if (Radio is { } radio)
                {
                    var c = Puntos[0];
                    double dy = (lat - c.Lat) * 111_320;
                    double dx = (lon - c.Lon) * 111_320 * Math.Cos(c.Lat * Math.PI / 180);
                    return Math.Sqrt(dx * dx + dy * dy) <= radio;
                }

                bool dentro = false;
                for (int i = 0, j = Puntos.Count - 1; i < Puntos.Count; j = i++)
                {
                    var (ay, ax) = Puntos[i];
                    var (by, bx) = Puntos[j];
                    if ((ay > lat) != (by > lat) && lon < (bx - ax) * (lat - ay) / (by - ay) + ax) dentro = !dentro;
                }
                return dentro;
            }
        }
    }
}
