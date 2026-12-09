using Microsoft.Extensions.Configuration;

namespace VelsatBackendAPI.Data.Services
{
    // Sección "ConduccionEficiente" de appsettings.json. Si falta algo se usan los valores del PDF.
    public class ConduccionEficienteOpciones
    {
        // Apagado por defecto: solo el servidor debe escribir el resumen.
        public bool ProcesoActivo { get; set; } = false;
        public int MinutosRecalculo { get; set; } = 15;
        public string HoraCierre { get; set; } = "02:00";

        // Intentos fallidos tras los cuales el proceso automático deja de reintentar un día.
        public const int MaxIntentos = 5;

        public TimeSpan HoraCierreTs =>
            TimeSpan.TryParse(HoraCierre, out var h) ? h : TimeSpan.FromHours(2);

        public static ConduccionEficienteOpciones Leer(IConfiguration configuration)
        {
            var o = new ConduccionEficienteOpciones();
            var s = configuration.GetSection("ConduccionEficiente");

            o.ProcesoActivo = s.GetValue("ProcesoActivo", o.ProcesoActivo);
            o.MinutosRecalculo = Math.Max(1, s.GetValue("MinutosRecalculo", o.MinutosRecalculo));
            o.HoraCierre = s["HoraCierre"] ?? o.HoraCierre;
            return o;
        }
    }
}
