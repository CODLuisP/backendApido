using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Convierte los registros de una placa en los puntos del gráfico de combustible. Función pura.
    public static class CombustibleCalculador
    {
        // Un salto de odómetro imposible (más rápido que esto) se descarta como dato erróneo.
        private const double MaxVelocidadOdometroKmh = 200;

        public static CombustibleReporte Calcular(IReadOnlyList<RegistroCombustible> registros)
        {
            var reporte = new CombustibleReporte();
            var offset = TimeSpan.FromHours(-5);

            long? litrosAnt = null;     // contador anterior (litros x 10)
            RegistroCombustible? odoAnt = null;
            long decilitros = 0;
            double metros = 0;

            foreach (var r in registros)
            {
                long tramo = 0;
                if (r.Combustible is { } c)
                {
                    // Solo cuentan los aumentos del contador; si baja (reinicio) ese tramo no suma.
                    if (litrosAnt is { } prev && c > prev) tramo = c - prev;
                    litrosAnt = c;
                }
                decilitros += tramo;

                if (r.Odometro is { } o)
                {
                    if (odoAnt?.Odometro is { } oa && o > oa)
                    {
                        long dt = r.Timestamp - odoAnt.Timestamp;
                        double d = o - oa;
                        if (dt > 0 && d / dt * 3.6 <= MaxVelocidadOdometroKmh) metros += d;
                    }
                    odoAnt = r;
                }

                var hora = DateTimeOffset.FromUnixTimeSeconds(r.Timestamp).ToOffset(offset);

                reporte.Puntos.Add(new CombustiblePunto
                {
                    Item = reporte.Puntos.Count + 1,
                    Fecha = hora.ToString("dd/MM/yyyy"),
                    Hora = hora.ToString("HH:mm:ss"),
                    Timestamp = r.Timestamp,
                    SpeedKph = r.SpeedKph,
                    Latitude = r.Latitude,
                    Longitude = r.Longitude,
                    Rpm = r.Rpm is { } rpm ? (int)rpm : null,
                    ContadorLitros = r.Combustible is { } cl ? cl / 10m : null,
                    LitrosTramo = tramo / 10m,
                    LitrosAcumulados = decilitros / 10m,
                    NivelTanquePct = r.NivelTanque is { } n ? (int)n : null
                });
            }

            var resumen = reporte.Resumen;
            resumen.Registros = reporte.Puntos.Count;
            resumen.Litros = decilitros / 10m;
            resumen.Km = Math.Round((decimal)(metros / 1000.0), 2);
            resumen.KmPorGalon = resumen.Litros > 0 && resumen.Km > 0
                ? Math.Round(resumen.Km / (resumen.Litros / 3.785m), 2)
                : null;
            resumen.NivelInicialPct = reporte.Puntos.FirstOrDefault(p => p.NivelTanquePct != null)?.NivelTanquePct;
            resumen.NivelFinalPct = reporte.Puntos.LastOrDefault(p => p.NivelTanquePct != null)?.NivelTanquePct;

            return reporte;
        }
    }
}
