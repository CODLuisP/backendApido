using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    public interface IConduccionResumenRepository
    {
        Task<List<string>> GetCuentasConTelemetria();

        Task<List<string>> GetPlacasConTelemetria(string codusuario);

        Task<List<LecturaCombustible>> GetCombustible(string codusuario, IReadOnlyCollection<string> placas, long desdeUnix, long hastaUnix);

        Task<List<ConduccionResumenControl>> GetControl(string codusuario, DateTime desde, DateTime hasta);

        // Borra las filas del día de la cuenta y guarda las nuevas (solo con IUnitOfWork, dentro de su transacción).
        Task ReemplazarDia(string codusuario, DateTime fecha, IReadOnlyCollection<ConduccionResumenFila> filas);

        // Configuración del puntaje de la cuenta; null si nunca la configuró.
        Task<ConduccionConfig?> GetConfig(string codusuario);

        Task GuardarConfig(string codusuario, ConduccionConfig config);

        Task GuardarControl(string codusuario, DateTime fecha, string estado, string? mensaje);
    }
}
