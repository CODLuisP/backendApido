using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VelsatBackendAPI.Data.Services;

namespace VelsatBackendAPI.Data.Repositories
{
    public interface IUnitOfWork : IDisposable
    {
        IUserRepository UserRepository { get; }

        IDatosCargainicialService DatosCargainicialService { get; }

        IHistoricosRepository HistoricosRepository { get; }

        IKilometrosRepository KilometrosRepository { get; }

        IServidorRepository ServidorRepository { get; }

        ITurnosRepository TurnosRepository { get; }

        IPasajerosRepository PasajerosRepository { get; }

        IPreplanRepository PreplanRepository { get; }

        IDocRepository DocRepository { get; }

        IRecorridoRepository RecorridoRepository { get; }

        IKmServicioRepository KmServicioRepository { get; }

        IGacelaRepository GacelaRepository { get; }

        ITalmaRepository TalmaRepository { get; }

        IAdminRepository AdminRepository { get; }

        IServTurismoRepository ServTurismoRepository { get; }

        INotificacionesRepository NotificacionesRepository { get; }

        IGeocercasRepository GeocercasRepository { get; }

        IGeocercasVehiculosRepository GeocercasVehiculosRepository { get; }

        IConfiguracionRepository ConfiguracionRepository { get; }

        IServiciosRutasRepository ServiciosRutasRepository { get; }

        IConductorTelemetriaRepository ConductorTelemetriaRepository { get; }
        IConduccionEficienteRepository ConduccionEficienteRepository { get; }

        void SaveChanges();

    }
}
