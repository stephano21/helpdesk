using ClosedXML.Excel;
using Helpdesk.Domain.Entities;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Cómo se formatea una columna en la hoja. Importa: una fecha escrita como texto no se ordena ni se filtra.</summary>
public enum ExcelFormat { Text, Number, Money, Date, DateTime }

public record ExcelColumn(string Header, ExcelFormat Format = ExcelFormat.Text);

/// <summary>
/// Un filtro aplicado al listado, tal como se imprime en la cabecera del archivo: («Estado», «En
/// servicio»). Sin esto, un Excel abierto tres meses después no dice de qué era.
/// </summary>
public record ExcelFilter(string Label, string Value);

/// <summary>
/// Genera los libros de Excel de los listados. Es deliberadamente tonto —recibe columnas y filas
/// ya resueltas— para que cada endpoint decida qué exporta sin que esta clase sepa de equipos ni
/// de tickets.
/// </summary>
public interface IExcelExporter
{
    byte[] Build(ExcelReport report);
}

/// <param name="SheetName">Nombre de la pestaña. Excel no admite más de 31 caracteres ni : \ / ? * [ ].</param>
/// <param name="Title">Encabezado del archivo, p. ej. «Equipos».</param>
/// <param name="Company">Empresa activa; va en la cabecera porque el sistema es multiempresa.</param>
/// <param name="Filters">Filtros aplicados al exportar. Vacío significa «todo el listado».</param>
/// <param name="Truncated">Si se alcanzó el tope de filas, para avisarlo dentro del propio archivo.</param>
public record ExcelReport(
    string SheetName,
    string Title,
    string Company,
    IReadOnlyList<ExcelColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<ExcelFilter>? Filters = null,
    bool Truncated = false);

public class ExcelExporter : IExcelExporter
{
    // El formato de fecha va en el estilo de la celda, no en el texto: así Excel las ordena como
    // fechas y quien recibe el archivo puede filtrar por rango.
    private const string DateFormat = "dd/mm/yyyy";
    private const string DateTimeFormat = "dd/mm/yyyy hh:mm";
    private const string MoneyFormat = "#,##0.00";

    public byte[] Build(ExcelReport report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(SafeSheetName(report.SheetName));

        var columnCount = Math.Max(report.Columns.Count, 1);
        var row = WriteHeader(sheet, report, columnCount);

        var headerRow = row;
        for (var c = 0; c < report.Columns.Count; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = report.Columns[c].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F497D");
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.WrapText = false;
        }

        row++;
        foreach (var data in report.Rows)
        {
            for (var c = 0; c < report.Columns.Count; c++)
            {
                var value = c < data.Count ? data[c] : null;
                Write(sheet.Cell(row, c + 1), value, report.Columns[c].Format);
            }
            row++;
        }

        if (report.Rows.Count > 0)
        {
            // El autofiltro sobre la cabecera es lo primero que busca quien abre el archivo.
            sheet.Range(headerRow, 1, row - 1, columnCount).SetAutoFilter();
        }

        // Congelar hasta la cabecera deja los títulos a la vista al bajar por miles de filas.
        sheet.SheetView.FreezeRows(headerRow);
        sheet.Columns(1, columnCount).AdjustToContents(headerRow, row - 1, 8, 55);

        if (report.Truncated)
        {
            var aviso = sheet.Cell(row + 1, 1);
            aviso.Value = $"El listado supera el tope de {report.Rows.Count:N0} filas por archivo y quedó recortado. " +
                          "Afine los filtros para exportarlo completo.";
            aviso.Style.Font.Italic = true;
            aviso.Style.Font.FontColor = XLColor.FromHtml("#B00020");
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>Escribe título, empresa, fecha y filtros. Devuelve la fila donde va la cabecera de la tabla.</summary>
    private static int WriteHeader(IXLWorksheet sheet, ExcelReport report, int columnCount)
    {
        var titulo = sheet.Cell(1, 1);
        titulo.Value = report.Title;
        titulo.Style.Font.Bold = true;
        titulo.Style.Font.FontSize = 15;
        titulo.Style.Font.FontColor = XLColor.FromHtml("#1F497D");
        sheet.Range(1, 1, 1, columnCount).Merge();

        var subtitulo = sheet.Cell(2, 1);
        subtitulo.Value = $"{report.Company} · generado el {DateTime.Now:dd/MM/yyyy HH:mm}";
        subtitulo.Style.Font.FontColor = XLColor.Gray;
        sheet.Range(2, 1, 2, columnCount).Merge();

        var row = 3;
        if (report.Filters is { Count: > 0 })
        {
            var detalle = string.Join("  ·  ", report.Filters.Select(f => $"{f.Label}: {f.Value}"));
            var celda = sheet.Cell(row, 1);
            celda.Value = $"Filtros aplicados —  {detalle}";
            celda.Style.Font.Italic = true;
            celda.Style.Font.FontColor = XLColor.Gray;
            sheet.Range(row, 1, row, columnCount).Merge();
            row++;
        }

        // Una fila en blanco separa la cabecera del archivo de la cabecera de la tabla.
        return row + 1;
    }

    private static void Write(IXLCell cell, object? value, ExcelFormat format)
    {
        if (value is null)
        {
            cell.Value = string.Empty;
            return;
        }

        switch (format)
        {
            case ExcelFormat.Money:
                cell.Value = Convert.ToDecimal(value);
                cell.Style.NumberFormat.Format = MoneyFormat;
                break;

            case ExcelFormat.Number:
                cell.Value = Convert.ToDouble(value);
                break;

            case ExcelFormat.Date:
                cell.Value = value is DateOnly d ? d.ToDateTime(TimeOnly.MinValue) : Convert.ToDateTime(value);
                cell.Style.NumberFormat.Format = DateFormat;
                break;

            case ExcelFormat.DateTime:
                // Las marcas de tiempo se guardan en UTC; se imprimen en hora local para que
                // coincidan con lo que muestra el panel.
                cell.Value = value is DateTimeOffset dto ? dto.ToLocalTime().DateTime : Convert.ToDateTime(value);
                cell.Style.NumberFormat.Format = DateTimeFormat;
                break;

            default:
                cell.Value = value.ToString();
                break;
        }
    }

    /// <summary>Excel rechaza el libro si el nombre de la pestaña pasa de 31 caracteres o trae : \ / ? * [ ].</summary>
    private static string SafeSheetName(string name)
    {
        var limpio = new string(name.Where(c => !":\\/?*[]".Contains(c)).ToArray()).Trim();
        if (limpio.Length == 0) limpio = "Datos";
        return limpio.Length <= 31 ? limpio : limpio[..31];
    }
}

/// <summary>Nombre del archivo que descarga el navegador: equipos-2026-09-16.xlsx.</summary>
public static class ExcelFileName
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static string For(string listado) => $"{listado}-{DateTime.Now:yyyy-MM-dd}.xlsx";

    /// <summary>Con el código de la empresa delante, para no confundir descargas de empresas distintas.</summary>
    public static string For(string listado, Company company) =>
        $"{listado}-{company.Code.ToLowerInvariant()}-{DateTime.Now:yyyy-MM-dd}.xlsx";
}
