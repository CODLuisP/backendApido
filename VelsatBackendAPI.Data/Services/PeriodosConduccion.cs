using System.Globalization;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Traduce los períodos del filtro de fecha de Conducción Eficiente a un rango concreto.
    // Todo se calcula en hora de Perú (UTC-5, sin horario de verano) y eventdata.timestamp es UTC.
    public static class PeriodosConduccion
    {
        public const string Hoy = "hoy";
        public const string Ayer = "ayer";
        public const string EstaSemana = "esta_semana";
        public const string UltimaSemana = "ultima_semana";
        public const string Ultimos7Dias = "ultimos_7_dias";
        public const string Ultimos30Dias = "ultimos_30_dias";
        public const string EsteMes = "este_mes";
        public const string UltimoMes = "ultimo_mes";
        public const string Personalizado = "personalizado";

        // Tope de días por consulta: cubre "este mes", "último mes" y "últimos 30 días".
        public const int MaxDiasConsulta = 31;

        private static readonly TimeSpan OffsetPeru = TimeSpan.FromHours(-5);

        public static DateTime AhoraPeru() => DateTime.UtcNow.AddHours(-5);

        // Devuelve el período o, si los datos no son válidos, un mensaje de error.
        // desde/hasta solo se usan con "personalizado": sin hora se toma 00:00 y 23:59:59.
        public static (PeriodoConduccion? Periodo, string? Error) Resolver(
            string? periodo, DateTime? desde, DateTime? hasta, DateTime ahoraPeru)
        {
            string tipo = Normalizar(periodo);
            DateTime hoy = ahoraPeru.Date;
            DateTime ini, fin;

            switch (tipo)
            {
                case Hoy:
                    ini = hoy;
                    fin = FinDeDia(hoy);
                    break;
                case Ayer:
                    ini = hoy.AddDays(-1);
                    fin = FinDeDia(ini);
                    break;
                case EstaSemana:
                    ini = hoy.AddDays(-DiasDesdeLunes(hoy));
                    fin = FinDeDia(hoy);
                    break;
                case UltimaSemana:
                    ini = hoy.AddDays(-DiasDesdeLunes(hoy) - 7);
                    fin = FinDeDia(ini.AddDays(6));
                    break;
                case Ultimos7Dias:
                    ini = hoy.AddDays(-6);
                    fin = FinDeDia(hoy);
                    break;
                case Ultimos30Dias:
                    ini = hoy.AddDays(-29);
                    fin = FinDeDia(hoy);
                    break;
                case EsteMes:
                    ini = new DateTime(hoy.Year, hoy.Month, 1);
                    fin = FinDeDia(hoy);
                    break;
                case UltimoMes:
                    ini = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-1);
                    fin = FinDeDia(ini.AddMonths(1).AddDays(-1));
                    break;
                case Personalizado:
                    if (desde == null || hasta == null)
                    {
                        return (null, "El período personalizado requiere los parámetros desde y hasta.");
                    }

                    ini = desde.Value;
                    // Sin hora (o 00:00) el rango llega al fin de ese día. Con hora y minutos (ej. 18:00) incluye
                    // todo ese minuto, como el selector de Frotcom: 18:00 llega hasta 18:00:59.
                    fin = hasta.Value.TimeOfDay == TimeSpan.Zero
                        ? FinDeDia(hasta.Value.Date)
                        : hasta.Value.Second == 0 && hasta.Value.Millisecond == 0 ? hasta.Value.AddSeconds(59) : hasta.Value;

                    if (fin < ini)
                    {
                        return (null, "La fecha final no puede ser anterior a la inicial.");
                    }
                    break;
                default:
                    return (null, "Período no válido. Use: hoy, ayer, esta_semana, ultima_semana, ultimos_7_dias, ultimos_30_dias, este_mes, ultimo_mes o personalizado.");
            }

            return (new PeriodoConduccion
            {
                Tipo = tipo,
                // Sin Kind: son hora de Perú y el JSON no debe llevar el sufijo Z.
                Desde = DateTime.SpecifyKind(ini, DateTimeKind.Unspecified),
                Hasta = DateTime.SpecifyKind(fin, DateTimeKind.Unspecified),
                DesdeUnix = ToUnix(ini),
                HastaUnix = ToUnix(fin)
            }, null);
        }

        public static bool TryParseFecha(string? texto, out DateTime fecha) =>
            DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha);

        private static string Normalizar(string? periodo) =>
            string.IsNullOrWhiteSpace(periodo) ? Hoy : periodo.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');

        private static int DiasDesdeLunes(DateTime dia) => ((int)dia.DayOfWeek + 6) % 7;

        private static DateTime FinDeDia(DateTime dia) => dia.Date.AddDays(1).AddSeconds(-1);

        private static long ToUnix(DateTime horaPeru) =>
            new DateTimeOffset(DateTime.SpecifyKind(horaPeru, DateTimeKind.Unspecified), OffsetPeru).ToUnixTimeSeconds();
    }
}
