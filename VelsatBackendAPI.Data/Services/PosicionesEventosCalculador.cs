using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Ubica cada evento de Traccar en el registro de posición más cercano de nuestra base. Función pura.
    public static class PosicionesEventosCalculador
    {
        public const int MaxDiferenciaSeg = 60;

        // registros: ordenados por Timestamp. horasUnix: una por evento (null si la hora no se pudo leer).
        public static List<PosicionEventoRespuesta> Ubicar(
            IReadOnlyList<RegistroPosicion> registros,
            IReadOnlyList<PosicionEventoEntrada> eventos,
            IReadOnlyList<long?> horasUnix)
        {
            var tiempos = registros.Select(r => r.Timestamp).ToArray();
            var salida = new List<PosicionEventoRespuesta>(eventos.Count);

            for (int i = 0; i < eventos.Count; i++)
            {
                var r = new PosicionEventoRespuesta { PositionId = eventos[i].PositionId, Hora = eventos[i].Hora };
                salida.Add(r);

                if (horasUnix[i] is not { } t || tiempos.Length == 0) continue;

                // Registro más cercano; si hay dos a la misma distancia, el anterior.
                int k = Array.BinarySearch(tiempos, t);
                if (k < 0)
                {
                    int siguiente = ~k;
                    int anterior = siguiente - 1;

                    if (anterior < 0) k = siguiente;
                    else if (siguiente >= tiempos.Length) k = anterior;
                    else k = t - tiempos[anterior] <= tiempos[siguiente] - t ? anterior : siguiente;
                }

                long dif = Math.Abs(tiempos[k] - t);
                if (dif > MaxDiferenciaSeg) continue;

                var reg = registros[k];
                r.Latitud = reg.Latitude;
                r.Longitud = reg.Longitude;
                r.VelocidadKmh = reg.SpeedKph is { } v ? Math.Round(v, 1) : null;
                r.Direccion = string.IsNullOrWhiteSpace(reg.Address) ? null : reg.Address;
                r.DiferenciaSeg = (int)dif;
            }

            return salida;
        }
    }
}
