using System.Globalization;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Recargas y caídas bruscas del nivel del tanque de UNA placa. Función pura.
    // Son las reglas que usa el front en Gráficos, para que las dos pantallas coincidan.
    public static class CombustibleEventosCalculador
    {
        public const int VentanaSeg = 20 * 60;
        private const int PuntosRecarga = 15;
        private const int PuntosCaida = 12;
        private const double VelocidadDetenidaKmh = 5;

        // Un nivel quieto por más de esto da por terminado el cambio.
        private const int MaxSegSinCambio = 5 * 60;

        public static List<EventoCombustible> Detectar(
            IReadOnlyList<RegistroNivel> registros, decimal? capacidadGal)
        {
            var r = registros.Where(x => x.NivelTanque != null).OrderBy(x => x.Timestamp).ToList();
            var eventos = new List<EventoCombustible>();
            int n = r.Count;
            if (n < 2) return eventos;

            // El sensor oscila con el movimiento: mediana de 5 lecturas.
            var nivel = new long[n];
            for (int i = 0; i < n; i++)
            {
                int ini = Math.Max(0, i - 2), fin = Math.Min(n - 1, i + 2);
                var v = new long[fin - ini + 1];
                for (int k = ini; k <= fin; k++) v[k - ini] = r[k].NivelTanque!.Value;
                Array.Sort(v);
                nivel[i] = v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2;
            }

            bool Detenida(int i) => (r[i].SpeedKph ?? 0) <= VelocidadDetenidaKmh;

            int desde = 0;
            while (desde < n - 1)
            {
                int signo = 0, hallado = -1;
                bool detenida = Detenida(desde);

                // Dentro de la ventana; si hay un hueco mayor, al menos con la lectura siguiente.
                for (int j = desde + 1; j < n && (j == desde + 1 || r[j].Timestamp - r[desde].Timestamp <= VentanaSeg); j++)
                {
                    detenida &= Detenida(j);
                    long dif = nivel[j] - nivel[desde];
                    if (dif >= PuntosRecarga) { signo = 1; hallado = j; break; }
                    if (dif <= -PuntosCaida && detenida) { signo = -1; hallado = j; break; }
                }

                if (hallado < 0) { desde++; continue; }

                // Inicio: la última lectura antes de que el nivel empiece a moverse.
                int inicio = desde;
                while (inicio + 1 < hallado && (nivel[inicio + 1] - nivel[inicio]) * signo <= 0) inicio++;

                // Fin: se extiende mientras siga cambiando en el mismo sentido.
                int final = hallado;
                for (int k = hallado + 1; k < n; k++)
                {
                    long paso = (nivel[k] - nivel[k - 1]) * signo;
                    if (paso < 0 || r[k].Timestamp - r[final].Timestamp > MaxSegSinCambio) break;
                    if (signo < 0 && !Detenida(k)) break;
                    if (paso > 0) final = k;
                }

                var reg = r[final];
                long puntos = Math.Abs(nivel[final] - nivel[inicio]);

                eventos.Add(new EventoCombustible
                {
                    Placa = reg.Placa,
                    Tipo = signo > 0 ? "recarga" : "caida",
                    Hora = DateTimeOffset.FromUnixTimeSeconds(reg.Timestamp)
                        .ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture),
                    HoraUnix = reg.Timestamp,
                    DuracionSeg = reg.Timestamp - r[inicio].Timestamp,
                    NivelAntesPct = (int)nivel[inicio],
                    NivelDespuesPct = (int)nivel[final],
                    Galones = capacidadGal is { } cap ? Math.Round(puntos * cap / 100m, 1) : null,
                    Latitud = reg.Latitude,
                    Longitud = reg.Longitude,
                    Direccion = string.IsNullOrWhiteSpace(reg.Address) ? null : reg.Address,
                    CodigoIbutton = ConduccionCalculador.Codigo(reg.Conductor)
                });

                desde = final;
            }

            return eventos;
        }
    }
}
