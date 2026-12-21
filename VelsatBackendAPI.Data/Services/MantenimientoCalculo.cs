using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Completa los campos calculados de un mantenimiento con la última lectura de la unidad.
    public static class MantenimientoCalculo
    {
        public const decimal ProximoPct = 85;

        public static void Calcular(Mantenimiento m, LecturaMotor lectura)
        {
            m.KmActual = lectura.Odometro is { } o ? Math.Round(o / 1000m, 1) : null;

            long? minutos = lectura.HorasMotor ?? lectura.HorasEquipo;
            m.HorasActual = minutos is { } h ? Math.Round(h / 60m, 1) : null;

            var (restanKm, avanceKm) = Avance(m.CadaKm, m.UltimoKm, m.KmActual);
            var (restanHoras, avanceHoras) = Avance(m.CadaHoras, m.UltimoHoras, m.HorasActual);

            m.KmRestantes = restanKm;
            m.HorasRestantes = restanHoras;

            // Si hay km y horas manda el que esté más avanzado (Max ignora los null).
            m.AvancePct = new[] { avanceKm, avanceHoras }.Max();

            m.Estado = m.AvancePct switch
            {
                null => "sin_dato",
                >= 100 => "vencido",
                >= ProximoPct => "proximo",
                _ => "ok"
            };
        }

        private static (decimal? Restante, decimal? AvancePct) Avance(decimal? cada, decimal? ultimo, decimal? actual)
        {
            if (cada is not > 0 || ultimo is not { } u || actual is not { } a) return (null, null);

            return (Math.Round(u + cada.Value - a, 1), Math.Round((a - u) * 100m / cada.Value, 1));
        }
    }
}
