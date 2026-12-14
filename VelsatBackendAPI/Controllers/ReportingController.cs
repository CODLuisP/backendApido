using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using VelsatBackendAPI.Data.Repositories;
using System.Data;
using VelsatBackendAPI.Model;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Drawing.ChartDrawing;
using ClosedXML.Excel.Drawings;
using System.Drawing;
using VelsatBackendAPI.Data.Services;

namespace VelsatBackendAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ReportingController : ControllerBase
    {
        private readonly IReadOnlyUnitOfWork _readOnlyUow; // ✅ Cambiar a ReadOnly

        public ReportingController(IReadOnlyUnitOfWork readOnlyUow) // ✅ Cambiar
        {
            _readOnlyUow = readOnlyUow;
        }


        // Reporte general y Excel
        [HttpGet("general/{fechaini}/{fechafin}/{deviceID}/{accountID}")]
        public IActionResult GetDataReporting(string fechaini, string fechafin, string deviceID, string accountID)
        {

            try
            {
                var resultado = _readOnlyUow.HistoricosRepository.GetDataReporting(fechaini, fechafin, deviceID, accountID);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los datos del reporte general", error = ex.Message });
            }

        }

        // Viajes de una unidad, armados por movimiento (la ignición aún no está conectada). Un viaje termina
        // cuando la unidad lleva detenida más de 5 minutos o cambia el conductor. Fechas en hora de Perú,
        // ej. 2026-12-08T00:00. Máximo 15 días.
        [HttpGet("viajes/{fechaini}/{fechafin}/{deviceID}/{accountID}")]
        public async Task<IActionResult> GetViajes(string fechaini, string fechafin, string deviceID, string accountID)
        {
            if (!DateTime.TryParse(System.Net.WebUtility.UrlDecode(fechaini), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var desde) ||
                !DateTime.TryParse(System.Net.WebUtility.UrlDecode(fechafin), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var hasta))
            {
                return BadRequest(new { mensaje = "Las fechas no son válidas (ej. 2026-12-08T00:00)." });
            }

            if (hasta < desde)
            {
                return BadRequest(new { mensaje = "La fecha final no puede ser anterior a la inicial." });
            }

            if ((hasta - desde).TotalDays > 15)
            {
                return Ok(new VelsatBackendAPI.Model.Telemetria.ViajesReporte
                {
                    Mensaje = "La diferencia entre las fechas es mayor a 15 días; seleccione otras fechas"
                });
            }

            try
            {
                var peru = TimeSpan.FromHours(-5);
                long desdeUnix = new DateTimeOffset(DateTime.SpecifyKind(desde, DateTimeKind.Unspecified), peru).ToUnixTimeSeconds();
                long hastaUnix = new DateTimeOffset(DateTime.SpecifyKind(hasta, DateTimeKind.Unspecified), peru).ToUnixTimeSeconds();

                // Se lee un margen antes y después para que salgan completos los viajes que cruzan el rango.
                var repo = _readOnlyUow.ConduccionEficienteRepository;
                var registros = await repo.GetRegistrosViaje(accountID, deviceID,
                    desdeUnix - ViajesCalculador.MargenSegundos, hastaUnix + ViajesCalculador.MargenSegundos);

                var geocercas = (await _readOnlyUow.GeocercasRepository.GetByAccount(accountID)).ToList();

                var codigos = registros.Select(r => ConduccionCalculador.Codigo(r.Conductor))
                    .Where(c => c != ConduccionCalculador.SinConductor).Distinct().ToList();
                var registrados = (await repo.GetConductores(accountID, codigos))
                    .ToDictionary(c => c.CodigoIbutton, StringComparer.OrdinalIgnoreCase);

                var reporte = ViajesCalculador.Calcular(registros, geocercas, registrados, desdeUnix, hastaUnix);

                if (reporte.Viajes.Count == 0)
                {
                    reporte.Mensaje = "No se encontró datos disponible en el rango de fechas ingresado";
                }

                return Ok(reporte);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los viajes", error = ex.Message });
            }
        }

        // Reporte de ignición: un punto por cada registro del equipo, más los periodos continuos encendido /
        // apagado / sin dato y un resumen. Fechas en hora de Perú, ej. 2026-12-08T07:00. Máximo 15 días.
        [HttpGet("ignicion/{fechaini}/{fechafin}/{deviceID}/{accountID}")]
        public async Task<IActionResult> GetIgnicion(string fechaini, string fechafin, string deviceID, string accountID)
        {
            if (!DateTime.TryParse(System.Net.WebUtility.UrlDecode(fechaini), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var desde) ||
                !DateTime.TryParse(System.Net.WebUtility.UrlDecode(fechafin), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var hasta))
            {
                return BadRequest(new { mensaje = "Las fechas no son válidas (ej. 2026-12-08T07:00)." });
            }

            if (hasta < desde)
            {
                return BadRequest(new { mensaje = "La fecha final no puede ser anterior a la inicial." });
            }

            if ((hasta - desde).TotalDays > 15)
            {
                return Ok(new VelsatBackendAPI.Model.Telemetria.IgnicionReporte
                {
                    Mensaje = "La diferencia entre las fechas es mayor a 15 días; seleccione otras fechas"
                });
            }

            try
            {
                var peru = TimeSpan.FromHours(-5);
                long desdeUnix = new DateTimeOffset(DateTime.SpecifyKind(desde, DateTimeKind.Unspecified), peru).ToUnixTimeSeconds();
                long hastaUnix = new DateTimeOffset(DateTime.SpecifyKind(hasta, DateTimeKind.Unspecified), peru).ToUnixTimeSeconds();

                var registros = await _readOnlyUow.ConduccionEficienteRepository.GetRegistrosIgnicion(accountID, deviceID, desdeUnix, hastaUnix);
                var reporte = IgnicionCalculador.Calcular(registros);

                if (reporte.Puntos.Count == 0)
                {
                    reporte.Mensaje = "No se encontró datos disponible en el rango de fechas ingresado";
                }

                return Ok(reporte);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener el reporte de ignición", error = ex.Message });
            }
        }

        // Reporte general de combustible: un punto por cada registro del equipo (minuto a minuto o segundo a
        // segundo, según como reporte la unidad), pensado para graficar. Fechas en hora de Perú, ej. 2026-12-08T07:00.
        // Por punto: contador de combustible (io83), litros del tramo, litros acumulados desde el inicio del
        // rango y nivel del tanque (io89). Incluye un resumen del rango. Máximo 15 días, igual que el general.
        [HttpGet("combustible/{fechaini}/{fechafin}/{deviceID}/{accountID}")]
        public async Task<IActionResult> GetCombustible(string fechaini, string fechafin, string deviceID, string accountID)
        {
            if (!DateTime.TryParse(System.Net.WebUtility.UrlDecode(fechaini), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var desde) ||
                !DateTime.TryParse(System.Net.WebUtility.UrlDecode(fechafin), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var hasta))
            {
                return BadRequest(new { mensaje = "Las fechas no son válidas (ej. 2026-12-08T07:00)." });
            }

            if (hasta < desde)
            {
                return BadRequest(new { mensaje = "La fecha final no puede ser anterior a la inicial." });
            }

            if ((hasta - desde).TotalDays > 15)
            {
                return Ok(new VelsatBackendAPI.Model.Telemetria.CombustibleReporte
                {
                    Mensaje = "La diferencia entre las fechas es mayor a 15 días; seleccione otras fechas"
                });
            }

            try
            {
                var peru = TimeSpan.FromHours(-5);
                long desdeUnix = new DateTimeOffset(DateTime.SpecifyKind(desde, DateTimeKind.Unspecified), peru).ToUnixTimeSeconds();
                long hastaUnix = new DateTimeOffset(DateTime.SpecifyKind(hasta, DateTimeKind.Unspecified), peru).ToUnixTimeSeconds();

                var registros = await _readOnlyUow.ConduccionEficienteRepository.GetRegistrosCombustible(accountID, deviceID, desdeUnix, hastaUnix);
                var reporte = CombustibleCalculador.Calcular(registros);

                if (reporte.Puntos.Count == 0)
                {
                    reporte.Mensaje = "No se encontró datos disponible en el rango de fechas ingresado";
                }

                return Ok(reporte);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener el reporte de combustible", error = ex.Message });
            }
        }

        [HttpGet("downloadExcelG/{fechaini}/{fechafin}/{deviceID}/{accountID}")]
        public async Task<IActionResult> DownloadExcelG(string fechaini, string fechafin, string deviceID, string accountID)
        {

            try
            {
                var datos = await _readOnlyUow.HistoricosRepository.GetDataReporting(fechaini, fechafin, deviceID, accountID);

                var user = _readOnlyUow.HistoricosRepository.UserName(deviceID);
                var excelBytes = await ConvertDataExcel(datos.ListaTablas, fechaini, fechafin, deviceID, user);
                string fileName = $"reporte_general_gps_{deviceID}.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al generar el archivo Excel", error = ex.Message });
            }

        }

        private async Task<byte[]> ConvertDataExcel(List<TablasReporting> datos, string fechaini, string fechafin, string deviceID, string user)
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("DatosGps");

                worksheet.Cell(12, 2).Value = "ITEM";
                worksheet.Cell(12, 3).Value = "FECHA";
                worksheet.Cell(12, 4).Value = "HORA";
                worksheet.Cell(12, 5).Value = "VELOCIDAD";
                worksheet.Cell(12, 6).Value = "LATITUD";
                worksheet.Cell(12, 7).Value = "LONGITUD";
                worksheet.Cell(12, 8).Value = "UBICACIÓN";

                bool colorAzul = true;

                for (int i = 0; i < datos.Count; i++)
                {
                    var gps = datos[i];

                }

                worksheet.Range("B9:C9").Merge();
                worksheet.Cell(9, 2).Value = "Fecha de Inicio:";
                worksheet.Cell(9, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 2).Style.Font.FontSize = 10;
                worksheet.Cell(9, 2).Style.Font.SetBold();

                worksheet.Range("B10:C10").Merge();
                worksheet.Cell(10, 2).Value = "Fecha de Fin:";
                worksheet.Cell(10, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 2).Style.Font.FontSize = 10;
                worksheet.Cell(10, 2).Style.Font.SetBold();

                string fechainiFormateada = DateTime.Parse(fechaini).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D9:E9").Merge();
                worksheet.Cell(9, 4).Value = fechainiFormateada;
                worksheet.Cell(9, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 4).Style.Font.FontSize = 10;
                worksheet.Cell(9, 4).Style.Font.SetBold();

                string fechafinFormateada = DateTime.Parse(fechafin).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D10:E10").Merge();
                worksheet.Cell(10, 4).Value = fechafinFormateada;
                worksheet.Cell(10, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 4).Style.Font.FontSize = 10;
                worksheet.Cell(10, 4).Style.Font.SetBold();

                worksheet.Range("B10:E10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("B10:E10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");
                worksheet.Range("F10:H10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("F10:H10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                var rangoCeldas = worksheet.Range("B4:H7");
                rangoCeldas.Merge();
                rangoCeldas.Value = "REPORTE GENERAL DE LA UNIDAD: " + deviceID.ToUpper();
                rangoCeldas.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                rangoCeldas.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                rangoCeldas.Style.Font.FontColor = XLColor.White;
                rangoCeldas.Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                rangoCeldas.Style.Font.FontName = "Calibri";
                rangoCeldas.Style.Font.FontSize = 16;
                rangoCeldas.Style.Font.SetBold();

                worksheet.Cell("I9").Value = "Generado el " + DateTime.Now.ToString("dd/MM/yyyy  HH:mm:ss");
                worksheet.Cell("I9").Style.Font.FontName = "Cambria";
                worksheet.Cell("I9").Style.Font.FontSize = 10;
                worksheet.Cell("I9").Style.Font.SetBold();
                worksheet.Cell("I9").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("I9").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                worksheet.Cell("I10").Value = "USUARIO : " + user.ToUpper();
                worksheet.Cell("I10").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("I10").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell("I10").Style.Font.FontName = "Cambria";
                worksheet.Cell("I10").Style.Font.FontSize = 10;
                worksheet.Cell("I10").Style.Font.SetBold();

                string imageUrl1 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/e880b9a3-e8f9-4278-9d06-6c2f661b8800/public";
                byte[] imageBytes1 = await DownloadImageAsync(imageUrl1);
                using (var ms1 = new MemoryStream(imageBytes1))
                {
                    var image = worksheet.AddPicture(ms1).MoveTo(worksheet.Cell("B4")).WithSize(81, 81);
                }


                var mergedRange = worksheet.Range("I4:I7");
                mergedRange.Merge();
                mergedRange.Style.Fill.BackgroundColor = XLColor.FromColor(System.Drawing.Color.FromArgb(224, 224, 224));
                mergedRange.Merge().Style.Alignment.WrapText = true;
                mergedRange.Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                mergedRange.Merge().Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                string imageUrl2 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/5fb05ad0-957b-4de1-ca5a-3eb24882fa00/public";
                byte[] imageBytes2 = await DownloadImageAsync(imageUrl2);
                using (var ms2 = new MemoryStream(imageBytes2))
                {
                    var image2 = worksheet.AddPicture(ms2).MoveTo(worksheet.Cell("I4"), new System.Drawing.Point(100, 0)).WithSize(240, 80);
                }


                worksheet.Row(12).Height = 40;
                for (int i = 2; i <= 8; i++)
                {
                    worksheet.Cell(12, i).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                    worksheet.Cell(12, i).Style.Font.Bold = true;
                    worksheet.Cell(12, i).Style.Font.FontColor = XLColor.White;
                    worksheet.Cell(12, i).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    worksheet.Cell(12, i).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }

                for (int i = 0; i < datos.Count; i++)
                {
                    var gps = datos[i];

                    string filaColorHex = colorAzul ? "#EDEFF2" : "#FFFFFF";
                    XLColor filaColor = XLColor.FromHtml(filaColorHex);


                    for (int j = 2; j <= 8; j++)
                    {
                        worksheet.Cell(i + 13, j).Value =
                            j == 2 ? (i + 1) :
                            (j == 3 ? gps.Fecha :
                            (j == 4 ? gps.Hora :
                            (j == 5 ? gps.SpeedKPH.ToString("0.0") + " KM/H" :
                            (j == 6 ? Math.Round(gps.Latitude, 5) :
                            (j == 7 ? Math.Round(gps.Longitude, 5) :
                            gps.Address)))));

                        worksheet.Cell(i + 13, j).Style.Fill.BackgroundColor = filaColor;
                        worksheet.Cell(i + 13, j).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        worksheet.Cell(i + 13, j).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                        if (j == 8)
                        {
                            worksheet.Cell(i + 13, j).Style.Alignment.WrapText = true;
                        }
                    }

                    colorAzul = !colorAzul;

                }

                worksheet.ShowGridLines = false;

                worksheet.Column(2).Width = 7;
                worksheet.Column(3).Width = 15;
                worksheet.Column(4).Width = 15;
                worksheet.Column(5).Width = 18;
                worksheet.Column(6).Width = 18;
                worksheet.Column(7).Width = 18;
                worksheet.Column(8).Width = 65;

                var tableRange = worksheet.Range(worksheet.Cell(12, 2), worksheet.LastCellUsed(XLCellsUsedOptions.All));

                // Centra horizontal y verticalmente toda la tabla

                tableRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                tableRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                int ultimaFila = 12 + datos.Count + 1;

                worksheet.Cell(ultimaFila, 2).Value = "Datos obtenidos del Sistema de Rastreo Vehicular de www.velsat.com.pe";

                worksheet.Range(ultimaFila, 2, ultimaFila, 8).Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                worksheet.Range(ultimaFila, 2, ultimaFila, 8).Merge().Style.Font.Italic = true;

                worksheet.Cell(ultimaFila, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");

                worksheet.Cell(ultimaFila, 2).Style.Font.FontColor = XLColor.White;


                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        private async Task<byte[]> DownloadImageAsync(string imageUrl)
        {
            using (var httpClient = new HttpClient())
            {
                return await httpClient.GetByteArrayAsync(imageUrl);
            }
        }

        [HttpGet("speed/{fechaini}/{fechafin}/{deviceId}/{speedKPH}/{accountID}")]
        public IActionResult GetDataSpeed(string fechaini, string fechafin, string deviceId, double speedKPH, string accountID)
        {

            try
            {
                var resultado = _readOnlyUow.HistoricosRepository.GetSpeedData(fechaini, fechafin, deviceId, speedKPH, accountID);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los datos de velocidad", error = ex.Message });
            }

        }

        [HttpGet("downloadExcelV/{fechaini}/{fechafin}/{deviceId}/{speedKPH}/{accountID}")]
        public async Task<IActionResult> DownloadExcelV(string fechaini, string fechafin, string deviceId, double speedKPH, string accountID)
        {

            try
            {
                var datos = await _readOnlyUow.HistoricosRepository.GetSpeedData(fechaini, fechafin, deviceId, speedKPH, accountID);

                var user = _readOnlyUow.HistoricosRepository.UserName(deviceId);
                var excelBytes = await ConvertSpeedDataExcel(datos, fechaini, fechafin, deviceId, user);
                string fileName = $"reporte_velocidad_gps_{deviceId}.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al generar el archivo Excel de velocidad", error = ex.Message });
            }

        }

        [HttpGet("speedall/{fechaini}/{fechafin}/{speedKPH}/{accountID}")]
        public async Task<IActionResult> GetDataSpeedAll(string fechaini, string fechafin, double speedKPH, string accountID)
        {
            try
            {
                var resultado = await _readOnlyUow.HistoricosRepository.GetAllSpeedData(fechaini, fechafin, speedKPH, accountID);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los datos de velocidad", error = ex.Message });
            }
        }

        [HttpGet("downloadExcelVall/{fechaini}/{fechafin}/{speedKPH}/{accountID}")]
        public async Task<IActionResult> DownloadExcelVall(string fechaini, string fechafin, double speedKPH, string accountID)
        {
            try
            {
                var datos = await _readOnlyUow.HistoricosRepository.GetAllSpeedData(fechaini, fechafin, speedKPH, accountID);

                var user = _readOnlyUow.HistoricosRepository.UserNameByAccount(accountID);
                var excelBytes = await ConvertSpeedDataAllExcel(datos, fechaini, fechafin, user);
                string fileName = $"reporte_velocidad_gps_todas_las_unidades.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al generar el archivo Excel de velocidad", error = ex.Message });
            }
        }


        // Genera el Excel de velocidad a partir de datos ya obtenidos por bloques de fechas
        [HttpPost("downloadExcelVFromData")]
        [RequestSizeLimit(209715200)]
        public async Task<IActionResult> DownloadExcelVFromData([FromBody] SpeedExcelRequest request)
        {
            try
            {
                if (request == null || request.Rows == null)
                    return BadRequest(new { message = "No se recibieron datos para generar el Excel" });

                byte[] excelBytes;
                string fileName;

                if (request.AllUnits)
                {
                    var user = _readOnlyUow.HistoricosRepository.UserNameByAccount(request.AccountID);
                    excelBytes = await ConvertSpeedDataAllExcel(request.Rows, request.FechaIni, request.FechaFin, user);
                    fileName = "reporte_velocidad_gps_todas_las_unidades.xlsx";
                }
                else
                {
                    var user = _readOnlyUow.HistoricosRepository.UserName(request.DeviceId);
                    excelBytes = await ConvertSpeedDataExcel(request.Rows, request.FechaIni, request.FechaFin, request.DeviceId, user);
                    fileName = $"reporte_velocidad_gps_{request.DeviceId}.xlsx";
                }

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al generar el archivo Excel de velocidad", error = ex.Message });
            }
        }

        private async Task<byte[]> ConvertSpeedDataExcel(List<SpeedReporting> speedData, string fechaini, string fechafin, string deviceId, string user)
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("SpeedData");

                worksheet.Cell(12, 2).Value = "ITEM";
                worksheet.Cell(12, 3).Value = "VELOCIDAD";
                worksheet.Cell(12, 4).Value = "FECHA";
                worksheet.Cell(12, 5).Value = "HORA";
                worksheet.Cell(12, 6).Value = "LATITUD";
                worksheet.Cell(12, 7).Value = "LONGITUD";
                worksheet.Cell(12, 8).Value = "UBICACIÓN";

                worksheet.Range("H12:J12").Merge();


                bool colorAzul = true;

                for (int i = 0; i < speedData.Count; i++)
                {
                    var speed = speedData[i];

                    worksheet.Cell(i + 13, 2).Value = speed.Item;
                    worksheet.Cell(i + 13, 3).Value = speed.SpeedKPH;
                    worksheet.Cell(i + 13, 4).Value = speed.Date;
                    worksheet.Cell(i + 13, 5).Value = speed.Time;
                    worksheet.Cell(i + 13, 6).Value = speed.Latitude.HasValue ? Math.Round(speed.Latitude.Value, 5) : (double?)null;
                    worksheet.Cell(i + 13, 7).Value = speed.Longitude.HasValue ? Math.Round(speed.Longitude.Value, 5) : (double?)null;
                    worksheet.Cell(i + 13, 8).Value = speed.Address;

                    worksheet.Range(i + 13, 8, i + 13, 10).Merge();

                }

                worksheet.Range("B9:C9").Merge();
                worksheet.Cell(9, 2).Value = "Fecha de Inicio:";
                worksheet.Cell(9, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 2).Style.Font.FontSize = 10;
                worksheet.Cell(9, 2).Style.Font.SetBold();

                worksheet.Range("B10:C10").Merge();
                worksheet.Cell(10, 2).Value = "Fecha de Fin:";
                worksheet.Cell(10, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 2).Style.Font.FontSize = 10;
                worksheet.Cell(10, 2).Style.Font.SetBold();

                worksheet.Range("B10:E10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("B10:E10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                string fechainiFormateada = DateTime.Parse(fechaini).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D9:E9").Merge();
                worksheet.Cell(9, 4).Value = fechainiFormateada;
                worksheet.Cell(9, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 4).Style.Font.FontSize = 10;
                worksheet.Cell(9, 4).Style.Font.SetBold();

                string fechafinFormateada = DateTime.Parse(fechafin).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D10:E10").Merge();
                worksheet.Cell(10, 4).Value = fechafinFormateada;
                worksheet.Cell(10, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 4).Style.Font.FontSize = 10;
                worksheet.Cell(10, 4).Style.Font.SetBold();

                worksheet.Range("F10:J10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("F10:J10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                var rangoCeldas = worksheet.Range("B4:H7");
                rangoCeldas.Merge();
                rangoCeldas.Value = "REPORTE DE VELOCIDAD DE LA UNIDAD: " + deviceId.ToUpper();
                rangoCeldas.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                rangoCeldas.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                rangoCeldas.Style.Font.FontColor = XLColor.White;
                rangoCeldas.Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                rangoCeldas.Style.Font.FontName = "Calibri";
                rangoCeldas.Style.Font.FontSize = 16;
                rangoCeldas.Style.Font.SetBold();

                worksheet.Cell("J9").Value = "Generado el " + DateTime.Now.ToString("dd/MM/yyyy  HH:mm:ss");
                worksheet.Cell("J9").Style.Font.FontName = "Cambria";
                worksheet.Cell("J9").Style.Font.FontSize = 10;
                worksheet.Cell("J9").Style.Font.SetBold();
                worksheet.Cell("J9").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("J9").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                worksheet.Cell("J10").Value = "USUARIO : " + user.ToUpper();
                worksheet.Cell("J10").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("J10").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell("J10").Style.Font.FontName = "Cambria";
                worksheet.Cell("J10").Style.Font.FontSize = 10;
                worksheet.Cell("J10").Style.Font.SetBold();

                string imageUrl1 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/e880b9a3-e8f9-4278-9d06-6c2f661b8800/public";
                byte[] imageBytes1 = await DownloadImageAsync(imageUrl1);
                using (var ms1 = new MemoryStream(imageBytes1))
                {
                    var image = worksheet.AddPicture(ms1).MoveTo(worksheet.Cell("B4")).WithSize(81, 81);
                }



                var mergedRange = worksheet.Range("I4:J7");
                mergedRange.Merge();
                mergedRange.Style.Fill.BackgroundColor = XLColor.FromColor(System.Drawing.Color.FromArgb(224, 224, 224));
                mergedRange.Merge().Style.Alignment.WrapText = true;
                mergedRange.Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                mergedRange.Merge().Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                string imageUrl2 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/5fb05ad0-957b-4de1-ca5a-3eb24882fa00/public";
                byte[] imageBytes2 = await DownloadImageAsync(imageUrl2);
                using (var ms2 = new MemoryStream(imageBytes2))
                {
                    var image2 = worksheet.AddPicture(ms2).MoveTo(worksheet.Cell("I4"), new System.Drawing.Point(100, 0)).WithSize(240, 80);
                }

                worksheet.Row(12).Height = 40;
                for (int i = 2; i <= 10; i++)
                {
                    worksheet.Cell(12, i).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                    worksheet.Cell(12, i).Style.Font.Bold = true;
                    worksheet.Cell(12, i).Style.Font.FontColor = XLColor.White;
                    worksheet.Cell(12, i).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    worksheet.Cell(12, i).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }

                for (int i = 0; i < speedData.Count; i++)
                {
                    var gps = speedData[i];

                    string filaColorHex = colorAzul ? "#EDEFF2" : "#FFFFFF";
                    XLColor filaColor = XLColor.FromHtml(filaColorHex);

                    for (int j = 2; j <= 10; j++)
                    {
                        worksheet.Cell(i + 13, j).Style.Fill.BackgroundColor = filaColor;
                        worksheet.Cell(i + 13, j).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        worksheet.Cell(i + 13, j).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                        if (j == 8)
                        {
                            worksheet.Cell(i + 13, j).Style.Alignment.WrapText = true;
                        }
                    }

                    colorAzul = !colorAzul;

                    colorAzul = !colorAzul;

                }

                worksheet.ShowGridLines = false;

                worksheet.Column(2).Width = 7;
                worksheet.Column(3).Width = 15;
                worksheet.Column(4).Width = 15;
                worksheet.Column(5).Width = 15;
                worksheet.Column(6).Width = 15;
                worksheet.Column(7).Width = 18;
                worksheet.Column(8).Width = 17;
                worksheet.Column(9).Width = 26;
                worksheet.Column(10).Width = 7;

                var tableRange = worksheet.Range(worksheet.Cell(12, 2), worksheet.LastCellUsed(XLCellsUsedOptions.All));

                tableRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                tableRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                int ultimaFila = 13 + speedData.Count;

                worksheet.Cell(ultimaFila, 2).Value = "Datos obtenidos del Sistema de Rastreo Vehicular de www.velsat.com.pe";

                worksheet.Range(ultimaFila, 2, ultimaFila, 10).Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                worksheet.Range(ultimaFila, 2, ultimaFila, 10).Merge().Style.Font.Italic = true;

                worksheet.Cell(ultimaFila, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");

                worksheet.Cell(ultimaFila, 2).Style.Font.FontColor = XLColor.White;



                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        private async Task<byte[]> ConvertSpeedDataAllExcel(List<SpeedReporting> speedData, string fechaini, string fechafin, string user)
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("SpeedData");

                worksheet.Cell(12, 2).Value = "ITEM";
                worksheet.Cell(12, 3).Value = "UNIDAD";
                worksheet.Cell(12, 4).Value = "VELOCIDAD";
                worksheet.Cell(12, 5).Value = "FECHA";
                worksheet.Cell(12, 6).Value = "HORA";
                worksheet.Cell(12, 7).Value = "LATITUD";
                worksheet.Cell(12, 8).Value = "LONGITUD";
                worksheet.Cell(12, 9).Value = "UBICACIÓN";

                worksheet.Range("I12:K12").Merge();

                bool colorAzul = true;

                for (int i = 0; i < speedData.Count; i++)
                {
                    var speed = speedData[i];

                    worksheet.Cell(i + 13, 2).Value = speed.Item;
                    worksheet.Cell(i + 13, 3).Value = speed.DeviceId?.ToUpper();
                    worksheet.Cell(i + 13, 4).Value = speed.SpeedKPH;
                    worksheet.Cell(i + 13, 5).Value = speed.Date;
                    worksheet.Cell(i + 13, 6).Value = speed.Time;
                    worksheet.Cell(i + 13, 7).Value = speed.Latitude.HasValue ? Math.Round(speed.Latitude.Value, 5) : (double?)null;
                    worksheet.Cell(i + 13, 8).Value = speed.Longitude.HasValue ? Math.Round(speed.Longitude.Value, 5) : (double?)null;
                    worksheet.Cell(i + 13, 9).Value = speed.Address;

                    worksheet.Range(i + 13, 9, i + 13, 11).Merge();
                }

                worksheet.Range("B9:C9").Merge();
                worksheet.Cell(9, 2).Value = "Fecha de Inicio:";
                worksheet.Cell(9, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 2).Style.Font.FontSize = 10;
                worksheet.Cell(9, 2).Style.Font.SetBold();

                worksheet.Range("B10:C10").Merge();
                worksheet.Cell(10, 2).Value = "Fecha de Fin:";
                worksheet.Cell(10, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 2).Style.Font.FontSize = 10;
                worksheet.Cell(10, 2).Style.Font.SetBold();

                worksheet.Range("B10:E10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("B10:E10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                string fechainiFormateada = DateTime.Parse(fechaini).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D9:E9").Merge();
                worksheet.Cell(9, 4).Value = fechainiFormateada;
                worksheet.Cell(9, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 4).Style.Font.FontSize = 10;
                worksheet.Cell(9, 4).Style.Font.SetBold();

                string fechafinFormateada = DateTime.Parse(fechafin).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D10:E10").Merge();
                worksheet.Cell(10, 4).Value = fechafinFormateada;
                worksheet.Cell(10, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 4).Style.Font.FontSize = 10;
                worksheet.Cell(10, 4).Style.Font.SetBold();

                worksheet.Range("F10:K10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("F10:K10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                var rangoCeldas = worksheet.Range("B4:I7");
                rangoCeldas.Merge();
                rangoCeldas.Value = "REPORTE DE VELOCIDAD - TODAS LAS UNIDADES";
                rangoCeldas.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                rangoCeldas.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                rangoCeldas.Style.Font.FontColor = XLColor.White;
                rangoCeldas.Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                rangoCeldas.Style.Font.FontName = "Calibri";
                rangoCeldas.Style.Font.FontSize = 16;
                rangoCeldas.Style.Font.SetBold();

                worksheet.Cell("K9").Value = "Generado el " + DateTime.Now.ToString("dd/MM/yyyy  HH:mm:ss");
                worksheet.Cell("K9").Style.Font.FontName = "Cambria";
                worksheet.Cell("K9").Style.Font.FontSize = 10;
                worksheet.Cell("K9").Style.Font.SetBold();
                worksheet.Cell("K9").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("K9").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                worksheet.Cell("K10").Value = "USUARIO : " + (user ?? "").ToUpper();
                worksheet.Cell("K10").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("K10").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell("K10").Style.Font.FontName = "Cambria";
                worksheet.Cell("K10").Style.Font.FontSize = 10;
                worksheet.Cell("K10").Style.Font.SetBold();

                string imageUrl1 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/e880b9a3-e8f9-4278-9d06-6c2f661b8800/public";
                byte[] imageBytes1 = await DownloadImageAsync(imageUrl1);
                using (var ms1 = new MemoryStream(imageBytes1))
                {
                    var image = worksheet.AddPicture(ms1).MoveTo(worksheet.Cell("B4")).WithSize(81, 81);
                }

                var mergedRange = worksheet.Range("J4:K7");
                mergedRange.Merge();
                mergedRange.Style.Fill.BackgroundColor = XLColor.FromColor(System.Drawing.Color.FromArgb(224, 224, 224));
                mergedRange.Merge().Style.Alignment.WrapText = true;
                mergedRange.Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                mergedRange.Merge().Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                string imageUrl2 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/5fb05ad0-957b-4de1-ca5a-3eb24882fa00/public";
                byte[] imageBytes2 = await DownloadImageAsync(imageUrl2);
                using (var ms2 = new MemoryStream(imageBytes2))
                {
                    var image2 = worksheet.AddPicture(ms2).MoveTo(worksheet.Cell("J4"), new System.Drawing.Point(100, 0)).WithSize(240, 80);
                }

                worksheet.Row(12).Height = 40;
                for (int i = 2; i <= 11; i++)
                {
                    worksheet.Cell(12, i).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                    worksheet.Cell(12, i).Style.Font.Bold = true;
                    worksheet.Cell(12, i).Style.Font.FontColor = XLColor.White;
                    worksheet.Cell(12, i).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    worksheet.Cell(12, i).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }

                for (int i = 0; i < speedData.Count; i++)
                {
                    string filaColorHex = colorAzul ? "#EDEFF2" : "#FFFFFF";
                    XLColor filaColor = XLColor.FromHtml(filaColorHex);

                    for (int j = 2; j <= 11; j++)
                    {
                        worksheet.Cell(i + 13, j).Style.Fill.BackgroundColor = filaColor;
                        worksheet.Cell(i + 13, j).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        worksheet.Cell(i + 13, j).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                        if (j == 9)
                        {
                            worksheet.Cell(i + 13, j).Style.Alignment.WrapText = true;
                        }
                    }

                    colorAzul = !colorAzul;
                }

                worksheet.ShowGridLines = false;

                worksheet.Column(2).Width = 7;
                worksheet.Column(3).Width = 15;
                worksheet.Column(4).Width = 15;
                worksheet.Column(5).Width = 15;
                worksheet.Column(6).Width = 15;
                worksheet.Column(7).Width = 15;
                worksheet.Column(8).Width = 18;
                worksheet.Column(9).Width = 17;
                worksheet.Column(10).Width = 26;
                worksheet.Column(11).Width = 7;

                var tableRange = worksheet.Range(worksheet.Cell(12, 2), worksheet.LastCellUsed(XLCellsUsedOptions.All));

                tableRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                tableRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                int ultimaFilaAll = 13 + speedData.Count;

                worksheet.Cell(ultimaFilaAll, 2).Value = "Datos obtenidos del Sistema de Rastreo Vehicular de www.velsat.com.pe";

                worksheet.Range(ultimaFilaAll, 2, ultimaFilaAll, 11).Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                worksheet.Range(ultimaFilaAll, 2, ultimaFilaAll, 11).Merge().Style.Font.Italic = true;

                worksheet.Cell(ultimaFilaAll, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");

                worksheet.Cell(ultimaFilaAll, 2).Style.Font.FontColor = XLColor.White;

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        // Datos de las paradas y Excel
        [HttpGet("stops/{fechaini}/{fechafin}/{deviceId}/{accountID}")]
        public IActionResult GetDataStops(string fechaini, string fechafin, string deviceId, string accountID)
        {

            try
            {
                var resultado = _readOnlyUow.HistoricosRepository.GetStopData(fechaini, fechafin, deviceId, accountID);
                return Ok(resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los datos de paradas", error = ex.Message });
            }

        }

        [HttpGet("downloadExcelS/{fechaini}/{fechafin}/{deviceID}/{accountID}")]
        public async Task<IActionResult> DownloadExcelS(string fechaini, string fechafin, string deviceID, string accountID)
        {

            try
            {
                var datos = await _readOnlyUow.HistoricosRepository.GetStopData(fechaini, fechafin, deviceID, accountID);

                var user = _readOnlyUow.HistoricosRepository.UserName(deviceID);
                var excelBytes = await ConvertStopDataExcel(datos, fechaini, fechafin, deviceID, user);
                string fileName = $"reporte_paradas_gps_{deviceID}.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al generar el archivo Excel de paradas", error = ex.Message });
            }

        }


        private async Task<byte[]> ConvertStopDataExcel(List<StopsReporting> stopsData, string fechaini, string fechafin, string deviceId, string user)
        {

            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("StopsData");

                worksheet.Cell(12, 2).Value = "ITEM";
                worksheet.Cell(12, 3).Value = "FECHA INICIO";
                worksheet.Cell(12, 4).Value = "HORA INICIO";
                worksheet.Cell(12, 5).Value = "FECHA FINAL";
                worksheet.Cell(12, 6).Value = "HORA FINAL";
                worksheet.Cell(12, 7).Value = "TIEMPO TOTAL";
                worksheet.Cell(12, 8).Value = "LATITUD";
                worksheet.Cell(12, 9).Value = "LONGITUD";
                worksheet.Cell(12, 10).Value = "UBICACIÓN";

                bool colorAzul = true;

                for (int i = 0; i < stopsData.Count; i++)
                {
                    var stop = stopsData[i];

                    worksheet.Cell(i + 13, 2).Value = stop.Item;
                    worksheet.Cell(i + 13, 3).Value = stop.StartDate;
                    worksheet.Cell(i + 13, 4).Value = stop.StartTime;
                    worksheet.Cell(i + 13, 5).Value = stop.EndDate;
                    worksheet.Cell(i + 13, 6).Value = stop.EndTime;
                    worksheet.Cell(i + 13, 7).Value = stop.TotalTime;
                    worksheet.Cell(i + 13, 8).Value = Math.Round(stop.Latitude, 5);
                    worksheet.Cell(i + 13, 9).Value = Math.Round(stop.Longitude, 5);
                    worksheet.Cell(i + 13, 10).Value = stop.Address;

                }

                worksheet.Range("B9:C9").Merge();
                worksheet.Cell(9, 2).Value = "Fecha de Inicio:";
                worksheet.Cell(9, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 2).Style.Font.FontSize = 10;
                worksheet.Cell(9, 2).Style.Font.SetBold();

                worksheet.Range("B10:C10").Merge();
                worksheet.Cell(10, 2).Value = "Fecha de Fin:";
                worksheet.Cell(10, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 2).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 2).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 2).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 2).Style.Font.FontSize = 10;
                worksheet.Cell(10, 2).Style.Font.SetBold();

                worksheet.Range("B10:E10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("B10:E10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                string fechainiFormateada = DateTime.Parse(fechaini).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D9:E9").Merge();
                worksheet.Cell(9, 4).Value = fechainiFormateada;
                worksheet.Cell(9, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(9, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(9, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(9, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(9, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(9, 4).Style.Font.FontSize = 10;
                worksheet.Cell(9, 4).Style.Font.SetBold();

                string fechafinFormateada = DateTime.Parse(fechafin).ToString("dd/MM/yyyy  HH:mm");
                worksheet.Range("D10:E10").Merge();
                worksheet.Cell(10, 4).Value = fechafinFormateada;
                worksheet.Cell(10, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(10, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell(10, 4).Style.Font.FontColor = XLColor.White;
                worksheet.Cell(10, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                worksheet.Cell(10, 4).Style.Font.FontName = "Cambria";
                worksheet.Cell(10, 4).Style.Font.FontSize = 10;
                worksheet.Cell(10, 4).Style.Font.SetBold();

                worksheet.Range("F10:J10").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
                worksheet.Range("F10:J10").Style.Border.BottomBorderColor = XLColor.FromHtml("#1a3446");

                var rangoCeldas = worksheet.Range("B4:H7");
                rangoCeldas.Merge();
                rangoCeldas.Value = "REPORTE DE PARADAS DE LA UNIDAD: " + deviceId.ToUpper();
                rangoCeldas.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                rangoCeldas.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                rangoCeldas.Style.Font.FontColor = XLColor.White;
                rangoCeldas.Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                rangoCeldas.Style.Font.FontName = "Calibri";
                rangoCeldas.Style.Font.FontSize = 16;
                rangoCeldas.Style.Font.SetBold();

                worksheet.Cell("J9").Value = "Generado el " + DateTime.Now.ToString("dd/MM/yyyy  HH:mm:ss");
                worksheet.Cell("J9").Style.Font.FontName = "Cambria";
                worksheet.Cell("J9").Style.Font.FontSize = 10;
                worksheet.Cell("J9").Style.Font.SetBold();
                worksheet.Cell("J9").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("J9").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                worksheet.Cell("J10").Value = "USUARIO : " + user.ToUpper();
                worksheet.Cell("J10").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                worksheet.Cell("J10").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                worksheet.Cell("J10").Style.Font.FontName = "Cambria";
                worksheet.Cell("J10").Style.Font.FontSize = 10;
                worksheet.Cell("J10").Style.Font.SetBold();

                string imageUrl1 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/e880b9a3-e8f9-4278-9d06-6c2f661b8800/public";
                byte[] imageBytes1 = await DownloadImageAsync(imageUrl1);
                using (var ms1 = new MemoryStream(imageBytes1))
                {
                    var image = worksheet.AddPicture(ms1).MoveTo(worksheet.Cell("B4")).WithSize(81, 81);
                }


                var mergedRange = worksheet.Range("I4:J7");
                mergedRange.Merge();
                mergedRange.Style.Fill.BackgroundColor = XLColor.FromColor(System.Drawing.Color.FromArgb(224, 224, 224));
                mergedRange.Merge().Style.Alignment.WrapText = true;
                mergedRange.Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                mergedRange.Merge().Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                string imageUrl2 = "https://imagedelivery.net/o0E1jB_kGKnYacpYCBFmZA/5fb05ad0-957b-4de1-ca5a-3eb24882fa00/public";
                byte[] imageBytes2 = await DownloadImageAsync(imageUrl2);
                using (var ms2 = new MemoryStream(imageBytes2))
                {
                    var image2 = worksheet.AddPicture(ms2).MoveTo(worksheet.Cell("I4"), new System.Drawing.Point(100, 0)).WithSize(240, 80);
                }

                worksheet.Row(12).Height = 40;
                for (int i = 2; i <= 10; i++)
                {
                    worksheet.Cell(12, i).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");
                    worksheet.Cell(12, i).Style.Font.Bold = true;
                    worksheet.Cell(12, i).Style.Font.FontColor = XLColor.White;
                    worksheet.Cell(12, i).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    worksheet.Cell(12, i).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }

                for (int i = 0; i < stopsData.Count; i++)
                {
                    var gps = stopsData[i];

                    string filaColorHex = colorAzul ? "#EDEFF2" : "#FFFFFF";
                    XLColor filaColor = XLColor.FromHtml(filaColorHex);

                    for (int j = 2; j <= 10; j++)
                    {
                        worksheet.Cell(i + 13, j).Style.Fill.BackgroundColor = filaColor;
                        worksheet.Cell(i + 13, j).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        worksheet.Cell(i + 13, j).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                        if (j == 8)
                        {
                            worksheet.Cell(i + 13, j).Style.Alignment.WrapText = true;
                        }
                    }

                    colorAzul = !colorAzul;

                    colorAzul = !colorAzul;

                }

                worksheet.ShowGridLines = false;

                worksheet.Column(2).Width = 7;
                worksheet.Column(3).Width = 15;
                worksheet.Column(4).Width = 15;
                worksheet.Column(5).Width = 15;
                worksheet.Column(6).Width = 15;
                worksheet.Column(7).Width = 18;
                worksheet.Column(8).Width = 18;
                worksheet.Column(9).Width = 18;
                worksheet.Column(10).Width = 55;

                var tableRange = worksheet.Range(worksheet.Cell(12, 2), worksheet.LastCellUsed(XLCellsUsedOptions.All));

                tableRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                tableRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                int ultimaFila = 13 + stopsData.Count;

                worksheet.Cell(ultimaFila, 2).Value = "Datos obtenidos del Sistema de Rastreo Vehicular de www.velsat.com.pe";

                worksheet.Range(ultimaFila, 2, ultimaFila, 10).Merge().Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                worksheet.Range(ultimaFila, 2, ultimaFila, 10).Merge().Style.Font.Italic = true;

                worksheet.Cell(ultimaFila, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1a3446");

                worksheet.Cell(ultimaFila, 2).Style.Font.FontColor = XLColor.White;


                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        [HttpGet("details/{fechaini}/{fechafin}/{deviceId}/{accountID}")]
        public IActionResult GetRouteDetails(string fechaini, string fechafin, string deviceId, string accountID)
        {

            try
            {
                var result = _readOnlyUow.HistoricosRepository.GetRouteDetails(fechaini, fechafin, deviceId, accountID);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los detalles de ruta", error = ex.Message });
            }

        }

        [HttpGet("filtersedapal")]
        public async Task<IActionResult> GetDevicesByRuta([FromQuery] string rutadefault)
        {
            if (string.IsNullOrEmpty(rutadefault))
                return BadRequest("El parámetro 'rutadefault' es requerido.");

            try
            {
                var devices = await _readOnlyUow.HistoricosRepository.DeviceFilterSedapal(rutadefault);

                if (devices == null || !devices.Any())
                    return NotFound("No se encontraron dispositivos para la ruta especificada.");

                return Ok(devices);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error al obtener los dispositivos filtrados", error = ex.Message });
            }

        }

    }
}