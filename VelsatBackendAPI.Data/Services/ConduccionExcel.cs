using ClosedXML.Excel;
using VelsatBackendAPI.Model.Telemetria;

namespace VelsatBackendAPI.Data.Services
{
    // Excel de "Conducción eficiente". Mismo estilo que los reportes de Velsat (kilómetros recorridos):
    // banner azul oscuro con logos, fechas del período, tabla con filas alternadas y pie de página.
    public static class ConduccionExcel
    {
        private const string LogoVelsat = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/e880b9a3-e8f9-4278-9d06-6c2f661b8800/public";
        private const string LogoMarca = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/5fb05ad0-957b-4de1-ca5a-3eb24882fa00/public";

        private static readonly XLColor Azul = XLColor.FromHtml("#1a3446");
        private static readonly XLColor Gris = XLColor.FromHtml("#EDEFF2");
        private static readonly XLColor Rojo = XLColor.FromHtml("#C0392B");

        // Colores estándar de Excel para bueno / regular / malo, según la nota de la columna.
        private static readonly (XLColor Fondo, XLColor Texto) NotaBuena = (XLColor.FromHtml("#C6EFCE"), XLColor.FromHtml("#006100"));
        private static readonly (XLColor Fondo, XLColor Texto) NotaRegular = (XLColor.FromHtml("#FFEB9C"), XLColor.FromHtml("#9C5700"));
        private static readonly (XLColor Fondo, XLColor Texto) NotaMala = (XLColor.FromHtml("#FFC7CE"), XLColor.FromHtml("#9C0006"));

        private record Columna(string Titulo, double Ancho, Func<ConduccionMetricas, object?> Valor, string? Formato = null,
            Func<ConduccionMetricas, int?>? Nota = null);

        public static async Task<byte[]> GenerarAsync(
            string clasificarPor, bool detallada, PeriodoConduccion periodo,
            IReadOnlyList<ConduccionVehiculo>? vehiculos, IReadOnlyList<ConduccionConductorResumen>? conductores,
            decimal puntajeAlerta = 7)
        {
            bool porVehiculo = clasificarPor == "vehiculos";

            var columnas = new List<Columna>();

            // Como en Frotcom: la simplificada muestra el puntaje total; la detallada, cada columna con el color de su nota.
            if (!detallada)
            {
                columnas.Add(new("PUNTOS", 11, m => m.Puntos.HasValue ? m.Puntos.Value : "—", "0.0"));
            }
            else
            {
                columnas.Add(new("ACEL. BAJA VEL.", 14, m => m.AceleracionesBaja, null, m => m.Notas.AceleracionesBaja));
                columnas.Add(new("ACEL. ALTA VEL.", 14, m => m.AceleracionesAlta, null, m => m.Notas.AceleracionesAlta));
                columnas.Add(new("FRENADA BAJA VEL.", 14, m => m.FrenadasBaja, null, m => m.Notas.FrenadasBaja));
                columnas.Add(new("FRENADA ALTA VEL.", 14, m => m.FrenadasAlta, null, m => m.Notas.FrenadasAlta));
                columnas.Add(new("GIROS BRUSCOS", 13, m => m.Giros, null, m => m.Notas.Giros));
                columnas.Add(new("RALENTÍ TOTAL (hh:mm)", 14, m => Hora(m.RalentiSeg)));
                columnas.Add(new("RALENTÍ EXCESIVO (hh:mm)", 15, m => Hora(m.RalentiExcesivoSeg), null, m => m.Notas.RalentiExcesivo));
                columnas.Add(new("RPM EXCESIVAS (hh:mm)", 14, m => Hora(m.RpmExcesoSeg), null, m => m.Notas.RpmExceso));
                columnas.Add(new("ALARMAS", 12, m => m.Alarmas, null, m => m.Notas.Alarmas));
            }

            columnas.Add(new("KILOMETRAJE (km)", 15, m => m.Km, "#,##0.00"));
            columnas.Add(new("TIEMPO DE CONDUCCIÓN (hh:mm)", 22, m => Hora(m.TiempoConduccionSeg)));
            columnas.Add(new("CONSUMO MEDIO (km/gal)", 17, m => m.ConsumoMedioKmGal.HasValue ? m.ConsumoMedioKmGal.Value : "—", "0.00"));
            columnas.Add(new("CONSUMO TOTAL (gal)", 15, m => m.ConsumoTotalGal.HasValue ? m.ConsumoTotalGal.Value : "—", "0.00"));
            columnas.Add(new("VELOCIDAD PROMEDIO (km/h)", 17, m => m.VelocidadPromedioKmh.HasValue ? m.VelocidadPromedioKmh.Value : "—", "0.0"));
            columnas.Add(new("BAJO RPM MÁXIMAS (%)", 15, m => m.BajoRpmMaxPct.HasValue ? m.BajoRpmMaxPct.Value : "—", "0.0"));
            columnas.Add(new("RALENTÍ / TIEMPO CON MOTOR ENCENDIDO (%)", 20, m => m.RalentiPct.HasValue ? m.RalentiPct.Value : "—", "0.0"));

            // Columnas B (item) y C y D (identificación) van antes de las numéricas.
            const int primeraNumerica = 5;
            int ultima = primeraNumerica + columnas.Count - 1;
            int panel = ultima + 1;

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("ConduccionEficiente");
            ws.ShowGridLines = false;

            // Banner: título, logos y panel gris
            var titulo = ws.Range(4, 2, 7, ultima);
            titulo.Merge();
            titulo.Value = "REPORTE DE CONDUCCIÓN EFICIENTE";
            titulo.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            titulo.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            titulo.Style.Font.FontColor = XLColor.White;
            titulo.Style.Fill.BackgroundColor = Azul;
            titulo.Style.Font.FontName = "Calibri";
            titulo.Style.Font.FontSize = 16;
            titulo.Style.Font.SetBold();

            var rangoPanel = ws.Range(4, panel, 7, panel);
            rangoPanel.Merge();
            rangoPanel.Style.Fill.BackgroundColor = XLColor.FromColor(System.Drawing.Color.FromArgb(224, 224, 224));

            // Datos del reporte
            Etiqueta(ws, 9, "Fecha de Inicio:", periodo.Desde.ToString("dd/MM/yyyy  HH:mm"), ultima);
            Etiqueta(ws, 10, "Fecha de Fin:", periodo.Hasta.ToString("dd/MM/yyyy  HH:mm"), ultima);
            ws.Range(10, 2, 10, panel).Style.Border.BottomBorder = XLBorderStyleValues.Thick;
            ws.Range(10, 2, 10, panel).Style.Border.BottomBorderColor = Azul;

            var generado = ws.Cell(9, panel);
            generado.Value = "Generado el " + DateTime.UtcNow.AddHours(-5).ToString("dd/MM/yyyy  HH:mm:ss");
            generado.Style.Font.FontName = "Cambria";
            generado.Style.Font.FontSize = 10;
            generado.Style.Font.SetBold();
            generado.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            var clasificacion = ws.Cell(10, panel);
            clasificacion.Value = (porVehiculo ? "Clasificado por vehículos" : "Clasificado por conductores") + (detallada ? " · Vista detallada" : " · Vista simplificada");
            clasificacion.Style.Font.FontName = "Cambria";
            clasificacion.Style.Font.FontSize = 9;
            clasificacion.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            // Encabezado de la tabla
            const int filaEncabezado = 12;
            var encabezados = new List<string> { "ITEM", porVehiculo ? "VEHÍCULO" : "CONDUCTOR", porVehiculo ? "CONDUCTORES" : "VEHÍCULOS" };
            encabezados.AddRange(columnas.Select(c => c.Titulo));

            for (int i = 0; i < encabezados.Count; i++)
            {
                var c = ws.Cell(filaEncabezado, 2 + i);
                c.Value = encabezados[i];
                c.Style.Fill.BackgroundColor = Azul;
                c.Style.Font.FontColor = XLColor.White;
                c.Style.Font.Bold = true;
                c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                c.Style.Alignment.WrapText = true;
            }
            ws.Row(filaEncabezado).Height = 48;

            // Filas
            var filas = porVehiculo
                ? vehiculos!.Select(v => (Metricas: (ConduccionMetricas)v, Id: v.Placa, Rel: Conductores(v))).ToList()
                : conductores!.Select(c => (Metricas: (ConduccionMetricas)c, Id: NombreConductor(c), Rel: string.Join(", ", c.Placas))).ToList();

            int fila = filaEncabezado + 1;
            bool gris = true;

            foreach (var f in filas)
            {
                ws.Cell(fila, 2).Value = fila - filaEncabezado;
                ws.Cell(fila, 3).Value = f.Id;
                ws.Cell(fila, 4).Value = f.Rel;

                for (int i = 0; i < columnas.Count; i++)
                {
                    var celda = ws.Cell(fila, primeraNumerica + i);
                    switch (columnas[i].Valor(f.Metricas))
                    {
                        case decimal d: celda.Value = d; break;
                        case int n: celda.Value = n; break;
                        case string s: celda.Value = s; break;
                    }
                    if (columnas[i].Formato != null) celda.Style.NumberFormat.Format = columnas[i].Formato;
                }

                var rango = ws.Range(fila, 2, fila, ultima);
                rango.Style.Fill.BackgroundColor = gris ? Gris : XLColor.White;
                rango.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ws.Cell(fila, 4).Style.Alignment.WrapText = true;

                // Vista detallada: cada columna con el color de su nota
                for (int i = 0; i < columnas.Count; i++)
                {
                    if (columnas[i].Nota?.Invoke(f.Metricas) is not { } nota) continue;
                    var (fondo, texto) = nota >= 8 ? NotaBuena : nota >= 5 ? NotaRegular : NotaMala;
                    var celda = ws.Cell(fila, primeraNumerica + i);
                    celda.Style.Fill.BackgroundColor = fondo;
                    celda.Style.Font.FontColor = texto;
                }

                // Puntaje bajo en rojo, como la alerta de la pantalla
                if (!detallada && f.Metricas.Puntos is { } p && p < puntajeAlerta)
                {
                    ws.Cell(fila, primeraNumerica).Style.Font.FontColor = Rojo;
                    ws.Cell(fila, primeraNumerica).Style.Font.Bold = true;
                }

                gris = !gris;
                fila++;
            }

            if (filas.Count == 0)
            {
                ws.Range(fila, 2, fila, ultima).Merge().Value = "Sin datos en el período seleccionado";
                ws.Cell(fila, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                fila++;
            }

            // Pie
            fila++;
            var pie = ws.Range(fila, 2, fila, ultima);
            pie.Merge();
            pie.Value = "Datos obtenidos del Sistema de Rastreo Vehicular de www.velsat.com.pe";
            pie.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            pie.Style.Font.Italic = true;
            pie.Style.Font.FontColor = XLColor.White;
            pie.Style.Fill.BackgroundColor = Azul;

            ws.Column(1).Width = 3;
            ws.Column(2).Width = 7;
            ws.Column(3).Width = 28;
            ws.Column(4).Width = 30;
            for (int i = 0; i < columnas.Count; i++) ws.Column(primeraNumerica + i).Width = columnas[i].Ancho;
            ws.Column(panel).Width = 38;

            ws.SheetView.FreezeRows(filaEncabezado);

            await PonerLogoAsync(ws, LogoVelsat, ws.Cell(4, 2), new System.Drawing.Point(0, 0), 81, 81);
            await PonerLogoAsync(ws, LogoMarca, ws.Cell(4, panel), new System.Drawing.Point(40, 5), 210, 70);

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        private static void Etiqueta(IXLWorksheet ws, int fila, string etiqueta, string valor, int ultima)
        {
            var e = ws.Range(fila, 2, fila, 3);
            e.Merge();
            e.Value = etiqueta;
            var v = ws.Range(fila, 4, fila, 5);
            v.Merge();
            v.Value = valor;

            foreach (var r in new[] { e, v })
            {
                r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                r.Style.Font.FontColor = XLColor.White;
                r.Style.Fill.BackgroundColor = Azul;
                r.Style.Font.FontName = "Cambria";
                r.Style.Font.FontSize = 10;
                r.Style.Font.SetBold();
            }
        }

        private static string Conductores(ConduccionVehiculo v)
        {
            var nombres = v.Conductores.Select(c => c.Registrado && !string.IsNullOrWhiteSpace(c.Nombre) ? c.Nombre! : c.CodigoIbutton).ToList();
            if (v.SinConductor) nombres.Add("Ningún conductor");
            return string.Join(", ", nombres);
        }

        private static string NombreConductor(ConduccionConductorResumen c) =>
            c.SinConductor ? "Ningún conductor"
            : c.Registrado && !string.IsNullOrWhiteSpace(c.Nombre) ? c.Nombre! : c.CodigoIbutton;

        private static string Hora(int segundos) => $"{segundos / 3600}:{segundos % 3600 / 60:00}";

        // Si no se puede bajar un logo, el reporte sale igual, sin la imagen.
        private static async Task PonerLogoAsync(IXLWorksheet ws, string url, IXLCell celda, System.Drawing.Point desfase, int ancho, int alto)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var bytes = await http.GetByteArrayAsync(url);
                using var ms = new MemoryStream(bytes);
                ws.AddPicture(ms).MoveTo(celda, desfase).WithSize(ancho, alto);
            }
            catch
            {
            }
        }
    }
}
