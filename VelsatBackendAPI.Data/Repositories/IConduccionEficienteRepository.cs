using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // Datos de la pantalla Conducción eficiente: registros en bruto (eventdata y tablas depuradas),
    // conductores registrados y configuración del puntaje.
    public interface IConduccionEficienteRepository
    {
        // Placas de la cuenta con telemetría activa.
        Task<List<string>> GetPlacas(string codusuario);

        // Registros de esas placas entre dos instantes (Unix, UTC), ordenados por placa y hora.
        // Lee eventdata y, si el rango toca días ya depurados, las tablas que lista historicos.
        Task<List<RegistroConduccion>> GetRegistros(string codusuario, IReadOnlyCollection<string> placas, long desdeUnix, long hastaUnix);

        // Conductores registrados con esos iButton.
        Task<List<ConductorRegistrado>> GetConductores(string codusuario, IReadOnlyCollection<string> codigos);

        // Configuración del puntaje de la cuenta; null si nunca la configuró.
        Task<ConduccionConfig?> GetConfig(string codusuario);

        // Solo con IUnitOfWork (dentro de su transacción).
        Task GuardarConfig(string codusuario, ConduccionConfig config);
    }
}
