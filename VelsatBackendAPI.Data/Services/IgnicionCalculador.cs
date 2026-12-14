using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Convierte los registros de una placa en el reporte de ignición. Función pura.
    //
    // El estado de un registro vale hasta el registro siguiente. Apagado, el equipo puede reportar muy de
    // vez en cuando, así que se mantiene; encendido (o sin dato) reporta seguido, y un silencio largo se
    // marca como "sin_dato" para no inventar horas de motor encendido.
    public static class IgnicionCalculador
    {
        public const int MaxSegundosSinReporte = 600;
        private const double VelocidadMovimientoKmh = 2;

        private const string Encendido = "encendido";
        private const string Apagado = "apagado";
        private const string SinDato = "sin_dato";

        private static readonly TimeSpan OffsetPeru = TimeSpan.FromHours(-5);

        public static IgnicionReporte Calcular(IReadOnlyList<RegistroIgnicion> registros)
        {
            var reporte = new IgnicionReporte();
            var resumen = reporte.Resumen;
            bool? anterior = null;   // último estado conocido

            for (int i = 0; i < registros.Count; i++)
            {
                var r = registros[i];
                var hora = Peru(r.Timestamp);

                reporte.Puntos.Add(new IgnicionPunto
                {
                    Item = i + 1,
                    Fecha = hora.ToString("dd/MM/yyyy"),
                    Hora = hora.ToString("HH:mm:ss"),
                    Timestamp = r.Timestamp,
                    Ignicion = r.Ignicion is { } ig ? (ig ? 1 : 0) : null,
                    SpeedKph = r.SpeedKph,
                    Rpm = r.Rpm is { } rpm ? (int)rpm : null,
                    Latitude = r.Latitude,
                    Longitude = r.Longitude
                });

                if (r.Ignicion is { } estadoActual)
                {
                    if (estadoActual && anterior == false) resumen.VecesEncendido++;
                    anterior = estadoActual;
                }

                if (i + 1 >= registros.Count) break;

                long dt = registros[i + 1].Timestamp - r.Timestamp;
                if (dt <= 0) continue;

                string estado = r.Ignicion == null ? SinDato : r.Ignicion.Value ? Encendido : Apagado;
                if (estado == Encendido && dt > MaxSegundosSinReporte) estado = SinDato;

                Agregar(reporte.Periodos, estado, r.Timestamp, r.Timestamp + dt);

                if (estado == Encendido)
                {
                    resumen.EncendidoSeg += dt;
                    if ((r.SpeedKph ?? 0) < VelocidadMovimientoKmh && (r.Rpm ?? 0) > 0) resumen.RalentiSeg += dt;
                }
                else if (estado == Apagado) resumen.ApagadoSeg += dt;
                else resumen.SinDatoSeg += dt;
            }

            resumen.Registros = reporte.Puntos.Count;
            return reporte;
        }

        // Une el tramo con el periodo anterior si tiene el mismo estado.
        private static void Agregar(List<IgnicionPeriodo> periodos, string estado, long desde, long hasta)
        {
            var ultimo = periodos.Count > 0 ? periodos[^1] : null;

            if (ultimo != null && ultimo.Estado == estado && ultimo.HastaUnix == desde)
            {
                ultimo.HastaUnix = hasta;
                ultimo.Hasta = Texto(hasta);
                ultimo.DuracionSeg = hasta - ultimo.DesdeUnix;
                return;
            }

            periodos.Add(new IgnicionPeriodo
            {
                Estado = estado,
                Desde = Texto(desde),
                Hasta = Texto(hasta),
                DesdeUnix = desde,
                HastaUnix = hasta,
                DuracionSeg = hasta - desde
            });
        }

        private static DateTimeOffset Peru(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix).ToOffset(OffsetPeru);

        private static string Texto(long unix) => Peru(unix).ToString("dd/MM/yyyy HH:mm:ss");
    }
}
