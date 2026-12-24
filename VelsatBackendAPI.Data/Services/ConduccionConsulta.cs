using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Arma lo que ve la pantalla a partir de los totales por (placa, conductor). Función pura.
    public static class ConduccionConsulta
    {
        private const decimal LitrosPorGalon = 3.785m;

        public static List<ConduccionVehiculo> PorVehiculo(
            IReadOnlyList<string> placas,
            IReadOnlyList<ConduccionAcumulado> acumulados,
            IReadOnlyDictionary<string, ConductorRegistrado> registrados,
            ConduccionConfig config)
        {
            var porPlaca = acumulados.ToLookup(a => a.Placa, StringComparer.OrdinalIgnoreCase);

            return placas.Select(placa =>
            {
                var filas = porPlaca[placa].ToList();
                var v = new ConduccionVehiculo { Placa = placa };
                Sumar(v, filas, config);

                v.Conductores = filas
                    .Where(f => f.CodigoIbutton != "")
                    // El que más manejó primero.
                    .OrderByDescending(f => f.Km)
                    .Select(f => Conductor(f.CodigoIbutton, registrados))
                    .ToList();

                v.SinConductor = filas.Count == 0 || filas.Any(f => f.CodigoIbutton == "");
                return v;
            }).ToList();
        }

        public static List<ConduccionConductorResumen> PorConductor(
            IReadOnlyList<ConduccionAcumulado> acumulados,
            IReadOnlyDictionary<string, ConductorRegistrado> registrados,
            ConduccionConfig config)
        {
            var lista = acumulados.GroupBy(a => a.CodigoIbutton, StringComparer.OrdinalIgnoreCase).Select(g =>
            {
                var filas = g.ToList();
                var r = new ConduccionConductorResumen
                {
                    CodigoIbutton = g.Key,
                    SinConductor = g.Key == "",
                    Placas = filas.Select(f => f.Placa).Distinct().OrderBy(p => p).ToList()
                };

                if (g.Key != "")
                {
                    var c = Conductor(g.Key, registrados);
                    r.Id = c.Id;
                    r.Nombre = c.Nombre;
                    r.Registrado = c.Registrado;
                }

                Sumar(r, filas, config);
                return r;
            });

            // Los conductores por nombre; "Ningún conductor" al final y los sin registrar por su código.
            return lista
                .OrderBy(r => r.SinConductor)
                .ThenBy(r => r.Nombre ?? r.CodigoIbutton, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        // Completa el conductor de cada evento y aplica los filtros opcionales.
        // conductores: códigos iButton ("" = sin conductor). tipos: frenada, aceleracion, giro, exceso, alarma.
        public static List<EventoConduccion> Eventos(
            IReadOnlyList<EventoConduccion> eventos,
            IReadOnlyDictionary<string, ConductorRegistrado> registrados,
            ISet<string>? conductores, ISet<string>? tipos)
        {
            var lista = new List<EventoConduccion>();

            foreach (var e in eventos)
            {
                if (conductores != null && !conductores.Contains(e.CodigoIbutton)) continue;
                if (tipos != null && !tipos.Contains(e.Tipo)) continue;

                if (e.CodigoIbutton != "")
                {
                    var c = Conductor(e.CodigoIbutton, registrados);
                    e.ConductorId = c.Id;
                    e.Conductor = c.Nombre;
                    e.ConductorRegistrado = c.Registrado;
                }

                lista.Add(e);
            }

            return lista;
        }

        // Totales de la flota por cada día del período (sin días futuros), aunque no haya actividad.
        public static List<ConduccionDia> SerieDiaria(
            PeriodoConduccion periodo, IReadOnlyList<ConduccionAcumulado> acumulados,
            ConduccionConfig config, DateTime hoyPeru)
        {
            var porDia = acumulados.ToLookup(a => a.Dia);
            var dias = new List<ConduccionDia>();
            var ultimo = periodo.Hasta.Date < hoyPeru.Date ? periodo.Hasta.Date : hoyPeru.Date;

            for (var dia = periodo.Desde.Date; dia <= ultimo; dia = dia.AddDays(1))
            {
                string fecha = dia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                var filas = porDia[fecha].ToList();

                var m = new ConduccionMetricas();
                Sumar(m, filas, config);

                dias.Add(new ConduccionDia
                {
                    Fecha = fecha,
                    UnidadesActivas = filas.GroupBy(f => f.Placa).Count(g => g.Sum(f => f.Km) > 0),
                    Km = m.Km,
                    ConsumoTotalGal = m.ConsumoTotalGal,
                    ConsumoMedioKmGal = m.ConsumoMedioKmGal,
                    Puntos = m.Puntos,
                    TiempoConduccionSeg = m.TiempoConduccionSeg,
                    RalentiSeg = m.RalentiSeg,
                    RalentiExcesivoSeg = m.RalentiExcesivoSeg,
                    Frenadas = m.Frenadas,
                    Aceleraciones = m.Aceleraciones,
                    Giros = m.Giros,
                    Excesos = m.Excesos,
                    Alarmas = m.Alarmas
                });
            }

            return dias;
        }

        // Puntos 0 a 10: se suman eventos y km del período y recién entonces se calcula (nunca promediar días).
        // Se parte de 10 y cada evento descuenta sus puntos por cada 100 km recorridos.
        public static decimal? Puntos(
            decimal km, int frenadas, int aceleraciones, int giros, int excesos, ConduccionConfig c)
        {
            if (km <= 0 || km < c.KmMinimo) return null;

            decimal descuentoPor100Km = (frenadas * c.PtsFrenada + aceleraciones * c.PtsAceleracion
                                       + giros * c.PtsGiro + excesos * c.PtsExceso) * 100m / km;

            return Math.Round(Math.Max(0m, Math.Min(10m, 10m - descuentoPor100Km)), 1);
        }

        private static void Sumar(ConduccionMetricas m, List<ConduccionAcumulado> filas, ConduccionConfig o)
        {
            m.Km = Math.Round(filas.Sum(f => f.Km), 2);
            m.TiempoConduccionSeg = filas.Sum(f => f.SegConduccion);
            m.Frenadas = filas.Sum(f => f.Frenadas);
            m.FrenadasAlta = filas.Sum(f => f.FrenadasAlta);
            m.FrenadasBaja = m.Frenadas - m.FrenadasAlta;
            m.Aceleraciones = filas.Sum(f => f.Aceleraciones);
            m.AceleracionesAlta = filas.Sum(f => f.AceleracionesAlta);
            m.AceleracionesBaja = m.Aceleraciones - m.AceleracionesAlta;
            m.RpmExcesoSeg = filas.Sum(f => f.SegRpmExceso);
            m.Giros = filas.Sum(f => f.Giros);
            m.Excesos = filas.Sum(f => f.Excesos);
            m.RalentiSeg = filas.Sum(f => f.SegRalenti);
            m.RalentiExcesivoSeg = filas.Sum(f => f.SegRalentiExcesivo);
            m.Alarmas = m.Excesos + filas.Sum(f => f.OtrasAlarmas);

            decimal litros = filas.Sum(f => f.Litros);
            decimal kmConLitros = filas.Sum(f => f.KmConLitros);
            m.ConsumoMedioKmGal = litros > 0 && kmConLitros > 0
                ? Math.Round(kmConLitros / (litros / LitrosPorGalon), 2)
                : null;

            m.ConsumoTotalGal = litros > 0 ? Math.Round(litros / LitrosPorGalon, 2) : null;

            if (m.TiempoConduccionSeg > 0)
            {
                m.VelocidadPromedioKmh = Math.Round(m.Km / (m.TiempoConduccionSeg / 3600m), 1);
                m.BajoRpmMaxPct = Math.Round(Math.Max(0m, 100m - m.RpmExcesoSeg * 100m / m.TiempoConduccionSeg), 1);
            }

            int motorEncendidoSeg = m.RalentiSeg + m.TiempoConduccionSeg;
            if (motorEncendidoSeg > 0) m.RalentiPct = Math.Round(m.RalentiSeg * 100m / motorEncendidoSeg, 1);

            m.Notas = NotasConduccionCalculo.Calcular(m, o);

            m.Puntos = Puntos(m.Km, m.Frenadas, m.Aceleraciones, m.Giros, m.Excesos, o);
        }

        private static ConduccionConductor Conductor(string codigo, IReadOnlyDictionary<string, ConductorRegistrado> registrados) =>
            registrados.TryGetValue(codigo, out var c)
                ? new ConduccionConductor
                {
                    Id = c.Id,
                    CodigoIbutton = c.CodigoIbutton,
                    Nombre = $"{c.Nombres} {c.Apellidos}".Trim(),
                    Registrado = true
                }
                : new ConduccionConductor { CodigoIbutton = codigo, Registrado = false };
    }
}
