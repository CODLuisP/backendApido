using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Nota de 1 a 10 por columna de la vista detallada. Los límites salen de los reportes de Frotcom de
    // MovilBus (unas 1.000 filas): la nota es la banda en la que cae el valor, igual que en Frotcom.
    //   - Eventos: cantidad por cada 100 km.
    //   - Tiempos: % del tiempo de conducción.
    // Cada arreglo tiene el valor máximo para nota 10, 9, 8 ... 2; por encima del último, nota 1.
    // Los límites marcados como "estimado" tenían pocos casos en los reportes y se completaron a mano.
    public static class NotasConduccionCalculo
    {
        private static readonly double[] AceleracionBaja = { 0.09, 0.26, 0.44, 0.65, 0.92, 1.32, 1.64, 2.37, 3.88 };
        private static readonly double[] AceleracionAlta = { 0.06, 0.16, 0.30, 0.435, 0.65, 0.85, 1.10, 1.60, 2.50 };   // 3 y 2 estimados
        private static readonly double[] FrenadaBaja = { 0.18, 0.29, 0.405, 0.525, 0.67, 0.84, 1.085, 1.42, 2.38 };
        private static readonly double[] FrenadaAlta = { 0.115, 0.20, 0.295, 0.395, 0.515, 0.67, 0.90, 1.10, 1.40 };    // 4, 3 y 2 estimados
        private static readonly double[] Giros = { 0.235, 0.42, 0.59, 0.73, 0.935, 1.165, 1.44, 2.96, 5.20 };
        private static readonly double[] Alarmas = { 0.0, 0.24, 0.53, 0.66, 1.0, 1.3, 1.45, 2.2, 2.9 };                  // 4 a 2 estimados
        private static readonly double[] RalentiExcesivoPct = { 0.17, 0.59, 0.97, 1.36, 1.92, 2.53, 3.33, 4.47, 7.0 };
        private static readonly double[] RpmExcesoPct = { 0.3, 0.95, 1.6, 2.3, 2.9, 3.6, 4.2, 5.5, 8.0 };               // estimados (Frotcom casi solo da 10 o 1)

        public static NotasConduccion Calcular(ConduccionMetricas m, ConduccionConfig config)
        {
            var notas = new NotasConduccion();

            if (m.Km > 0 && m.Km >= config.KmMinimo)
            {
                double km = (double)m.Km;
                int? PorKm(int cantidad, double[] limites) => Banda(cantidad * 100.0 / km, limites);

                notas.AceleracionesBaja = PorKm(m.AceleracionesBaja, AceleracionBaja);
                notas.AceleracionesAlta = PorKm(m.AceleracionesAlta, AceleracionAlta);
                notas.FrenadasBaja = PorKm(m.FrenadasBaja, FrenadaBaja);
                notas.FrenadasAlta = PorKm(m.FrenadasAlta, FrenadaAlta);
                notas.Giros = PorKm(m.Giros, Giros);
                notas.Excesos = PorKm(m.Excesos, Alarmas);
                notas.Alarmas = PorKm(m.Alarmas, Alarmas);
            }

            if (m.TiempoConduccionSeg > 0)
            {
                double t = m.TiempoConduccionSeg;
                notas.RalentiExcesivo = Banda(m.RalentiExcesivoSeg * 100.0 / t, RalentiExcesivoPct);
                notas.RpmExceso = Banda(m.RpmExcesoSeg * 100.0 / t, RpmExcesoPct);
            }

            return notas;
        }

        public static int Banda(double valor, double[] limites)
        {
            for (int i = 0; i < limites.Length; i++)
            {
                if (valor <= limites[i]) return 10 - i;
            }
            return 1;
        }
    }
}
