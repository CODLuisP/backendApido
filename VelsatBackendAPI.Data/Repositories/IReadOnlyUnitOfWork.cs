using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VelsatBackendAPI.Data.Services;

namespace VelsatBackendAPI.Data.Repositories
{
    /// <summary>
    /// Interfaz para operaciones de solo lectura (sin transacciones)
    /// </summary>
    public interface IReadOnlyUnitOfWork : IDisposable
    {
        IDatosCargainicialService DatosCargainicialService { get; }

        IServidorRepository ServidorRepository { get; }

        IHistoricosRepository HistoricosRepository { get; }

        IKilometrosRepository KilometrosRepository { get; }

        IKmServicioRepository KmServicioRepository { get; }

        IRecorridoRepository RecorridoRepository { get; } 

        IUserRepository UserRepository { get; }

        IGacelaRepository GacelaRepository { get; }

        IPasajerosRepository PasajerosRepository { get; }

        IPreplanRepository PreplanRepository { get; }

        ITurnosRepository TurnosRepository { get; }

        ITalmaRepository TalmaRepository { get; }

        IAdminRepository AdminRepository { get; }

        IDocRepository DocRepository { get; }

        IServTurismoRepository ServTurismoRepository { get; }

        INotificacionesRepository NotificacionesRepository { get; }

        IGeocercasRepository GeocercasRepository { get; }

        IGeocercasVehiculosRepository GeocercasVehiculosRepository { get; }

        IConfiguracionRepository ConfiguracionRepository { get; }

        IServiciosRutasRepository ServiciosRutasRepository { get; }

        IServicioActualRepository ServicioActualRepository { get; }

        IConductorTelemetriaRepository ConductorTelemetriaRepository { get; }
        IConduccionResumenRepository ConduccionResumenRepository { get; }

        IConduccionEficienteRepository ConduccionEficienteRepository { get; }
    }
}