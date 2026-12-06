using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Repositories
{
    public interface IConduccionEficienteRepository
    {
        // Vehículos con telemetría de la cuenta y los conductores que los manejaron entre dos instantes (Unix, UTC).
        Task<List<ConduccionVehiculo>> GetVehiculosConConductores(string codusuario, long desdeUnix, long hastaUnix);
    }
}
