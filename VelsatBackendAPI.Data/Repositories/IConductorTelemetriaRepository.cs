using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    public interface IConductorTelemetriaRepository
    {
        Task<List<ConductorTelemetria>> GetByUsuario(string codusuario);

        Task<ConductorTelemetria?> GetById(int id);

        Task<bool> ExisteCodigoIbutton(string codusuario, string codigoIbutton, int? excluirId = null);

        Task<bool> ExisteDni(string codusuario, string dni, int? excluirId = null);

        Task<int> Insert(ConductorTelemetriaRequest conductor);

        Task<int> Update(int id, ConductorTelemetriaRequest conductor);

        Task<int> Delete(int id);

        Task<int> ActualizarEstadoTraccar(int id, int? traccarDriverId, bool traccarSync);
    }
}
