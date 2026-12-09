using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    // Lectura de la pantalla Conducción eficiente, siempre desde conduccion_resumen_diario.
    public interface IConduccionEficienteRepository
    {
        // Placas de la cuenta con telemetría activa.
        Task<List<string>> GetPlacas(string codusuario);

        // Suma por (placa, conductor) de los días entre desde y hasta (ambos incluidos, solo la fecha).
        Task<List<ConduccionAcumulado>> GetAcumulado(string codusuario, DateTime desde, DateTime hasta);

        // Conductores registrados con esos iButton.
        Task<List<ConductorRegistrado>> GetConductores(string codusuario, IReadOnlyCollection<string> codigos);
    }
}
