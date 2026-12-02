using System.Globalization;
using Helpdesk.Domain.Entities;
using Helpdesk.Domain.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Renderiza el acta reproduciendo la plantilla vigente de cada empresa (ver docs/actas/*.pdf):
/// ICARGY imprime una banda de color a sangre completa con su logo encima; EFACTURITY no lleva
/// banda, sólo el logo arriba a la izquierda. El resto del documento es idéntico en ambas.
/// </summary>
public interface IActaPdfGenerator
{
    byte[] Render(Acta acta, Company company, byte[]? logo, byte[]? emitterSignature, byte[]? receiverSignature);
}

public class ActaPdfGenerator : IActaPdfGenerator
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-EC");

    // Lato viene embebida en QuestPDF: el PDF se ve igual en el contenedor Linux y en Windows.
    private const string FontFamily = "Lato";
    private const string DefaultAccent = "#1F497D";

    /// <summary>Margen lateral del contenido. La banda del encabezado lo ignora para llegar al borde.</summary>
    private const float SideMargin = 56f; // ≈ 2 cm

    public byte[] Render(Acta acta, Company company, byte[]? logo, byte[]? emitterSignature, byte[]? receiverSignature)
    {
        var brand = ParseColor(company.PrimaryColor, DefaultAccent);
        var titleColor = ParseColor(company.TitleColor, brand);

        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                // Sin margen de página: sólo así la banda del encabezado llega de borde a borde,
                // como en el acta original. El contenido aplica su propio margen lateral.
                page.Margin(0);
                page.DefaultTextStyle(t => t.FontFamily(FontFamily).FontSize(10).FontColor(Colors.Black));

                page.Header().Element(c => ComposeHeader(c, acta, company, logo, brand));
                page.Content()
                    .PaddingHorizontal(SideMargin)
                    .PaddingTop(company.ActaHeaderStyle == ActaHeaderStyle.Band ? 26 : 18)
                    .Element(c => ComposeContent(c, acta, brand, titleColor, emitterSignature, receiverSignature));
                page.Footer()
                    .PaddingHorizontal(SideMargin)
                    .PaddingBottom(28)
                    .Element(c => ComposeFooter(c, acta, company));
            });
        }).GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, Acta acta, Company company, byte[]? logo, string brand)
    {
        if (company.ActaHeaderStyle == ActaHeaderStyle.Band)
        {
            var onBrand = ContrastingTextColor(brand);

            container.Background(brand).PaddingVertical(20).PaddingHorizontal(SideMargin).Row(row =>
            {
                row.RelativeItem().AlignLeft().AlignMiddle().Element(c =>
                {
                    // FitArea y no FitHeight: un logo muy apaisado crecería a lo ancho hasta
                    // desbordar la fila y QuestPDF abortaría la maquetación.
                    if (logo is not null) c.MaxHeight(30).Image(logo).FitArea();
                    else c.Text(company.Name.ToUpper(Es)).Bold().FontSize(17).FontColor(onBrand);
                });

                row.ConstantItem(190).AlignRight().AlignMiddle()
                    .Text($"N.º: {acta.Number}").Bold().FontSize(11).FontColor(onBrand);
            });

            return;
        }

        // Plantilla sin banda: el logo y el número comparten la primera línea sobre fondo blanco.
        container.PaddingTop(34).PaddingHorizontal(SideMargin).Row(row =>
        {
            row.RelativeItem().AlignLeft().AlignTop().Element(c =>
            {
                if (logo is not null) c.MaxHeight(52).Image(logo).FitArea();
                else c.Text(company.Name.ToUpper(Es)).Bold().FontSize(15);
            });

            row.ConstantItem(190).AlignRight().AlignMiddle()
                .Text($"N.º: {acta.Number}").Bold().FontSize(11);
        });
    }

    private static void ComposeContent(
        IContainer container, Acta acta, string brand, string titleColor,
        byte[]? emitterSignature, byte[]? receiverSignature)
    {
        container.Column(col =>
        {
            col.Spacing(12);

            col.Item().AlignCenter().Text(acta.Title.ToUpper(Es))
                .Bold().FontSize(15).FontColor(titleColor).LineHeight(1.2f);

            col.Item().PaddingTop(10).Text(text =>
            {
                text.Justify();
                text.Span($"En la ciudad de {acta.City}, a los ");
                text.Span(acta.ActaDate.Day.ToString()).SemiBold();
                text.Span(" días del mes de ");
                text.Span(Es.DateTimeFormat.GetMonthName(acta.ActaDate.Month)).SemiBold();
                text.Span(" de ");
                text.Span(acta.ActaDate.Year.ToString()).SemiBold();
                text.Span(acta.Type == ActaType.Delivery
                    ? ", se realiza la presente Acta de Entrega y Recepción de equipos informáticos entre:"
                    : ", se realiza la presente Acta de Devolución y Recepción de equipos informáticos entre:");
            });

            col.Item().PaddingTop(6).Column(parties =>
            {
                parties.Spacing(2);
                parties.Item().Text(t => { t.Span("EMISOR").SemiBold(); t.Span($": {acta.EmitterName.ToUpper(Es)}"); });
                parties.Item().Text(t => { t.Span("RECEPTOR").SemiBold(); t.Span($": {acta.ReceiverName.ToUpper(Es)}"); });

                // El CARGO impreso es el de la contraparte externa al departamento de IT.
                var position = acta.Type == ActaType.Delivery ? acta.ReceiverPosition : acta.EmitterPosition;
                if (!string.IsNullOrWhiteSpace(position))
                    parties.Item().Text(t => { t.Span("CARGO").SemiBold(); t.Span($": {position.ToUpper(Es)}"); });

                // En una custodia de área la persona firma por el sitio, no por sí misma: sin esta
                // línea el acta diría que se llevó un televisor de 55 pulgadas a su casa.
                if (!string.IsNullOrWhiteSpace(acta.LocationName))
                    parties.Item().Text(t => { t.Span("UBICACIÓN").SemiBold(); t.Span($": {acta.LocationName.ToUpper(Es)}"); });
            });

            col.Item().PaddingTop(6).Text(acta.Type == ActaType.Delivery
                ? "Con el objeto de dejar constancia la entrega de los equipos informáticos se detalla a continuación:"
                : "Con el objeto de dejar constancia la devolución de los equipos informáticos se detalla a continuación:")
                .Justify();

            col.Item().PaddingTop(4).Element(c => ComposeItemsTable(c, acta, brand));

            col.Item().PaddingTop(6).Text(t =>
            {
                t.Span("Observaciones").SemiBold();
                t.Span(": ");
                t.Span(string.IsNullOrWhiteSpace(acta.Observations)
                    ? "_______________________________________________________________"
                    : acta.Observations);
            });

            col.Item().PaddingTop(8).Column(dec =>
            {
                dec.Spacing(6);
                dec.Item().Text(t => { t.Span("Declaración").SemiBold(); t.Span(":"); });
                dec.Item().Text(acta.DeclarationText).Justify().LineHeight(1.35f);
            });

            col.Item().PaddingTop(12).Text("Firmas");
            col.Item().PaddingTop(20).Element(c => ComposeSignatures(c, acta, emitterSignature, receiverSignature));
        });
    }

    private static void ComposeItemsTable(IContainer container, Acta acta, string brand)
    {
        var onBrand = ContrastingTextColor(brand);

        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.5f); // EMISOR
                columns.RelativeColumn(1.5f); // RECEPTOR
                columns.RelativeColumn(1.1f); // TIPO
                columns.RelativeColumn(2.4f); // CARACTERÍSTICAS
                columns.RelativeColumn(1.5f); // ALMACENAMIENTO
                columns.RelativeColumn(1.4f); // SERIE
                columns.RelativeColumn(1.0f); // ESTADO
            });

            table.Header(header =>
            {
                foreach (var title in new[] { "EMISOR", "RECEPTOR", "TIPO", "CARACTERÍSTICAS", "ALMACENAMIENTO", "SERIE", "ESTADO" })
                    header.Cell().Background(brand).Padding(4)
                        .Text(title).FontSize(7.5f).Bold().FontColor(onBrand);
            });

            foreach (var item in acta.Items.OrderBy(i => i.LineNumber))
            {
                table.Cell().Element(BodyCell).Text(item.EmitterLabel).FontSize(8);
                table.Cell().Element(BodyCell).Text(item.ReceiverLabel).FontSize(8);
                table.Cell().Element(BodyCell).Text(item.AssetType).FontSize(8);
                table.Cell().Element(BodyCell).Text(item.Characteristics ?? "-").FontSize(8);
                table.Cell().Element(BodyCell).Text(item.Storage ?? "-").FontSize(8);
                table.Cell().Element(BodyCell).Text(item.SerialNumber ?? "-").FontSize(8);
                table.Cell().Element(BodyCell).Text(item.Condition).FontSize(8);
            }
        });

        static IContainer BodyCell(IContainer c) => c.PaddingVertical(3).PaddingHorizontal(4);
    }

    private static void ComposeSignatures(
        IContainer container, Acta acta, byte[]? emitterSignature, byte[]? receiverSignature)
    {
        container.Row(row =>
        {
            row.RelativeItem().Element(c => SignatureBlock(
                c, "EMISOR", acta.EmitterName, acta.EmitterPosition, emitterSignature, acta.EmitterSignedAt));
            row.ConstantItem(50);
            row.RelativeItem().Element(c => SignatureBlock(
                c, "RECEPTOR", acta.ReceiverName, acta.ReceiverPosition, receiverSignature, acta.ReceiverSignedAt));
        });

        static void SignatureBlock(IContainer c, string role, string name, string? position, byte[]? signature, DateTimeOffset? signedAt)
        {
            c.Column(col =>
            {
                col.Spacing(2);
                col.Item().Height(46).AlignBottom().AlignCenter().Element(sig =>
                {
                    // Una rúbrica ancha —lo normal al firmar en pantalla— desbordaría la columna
                    // con FitHeight. FitArea la encaja dentro del alto y del ancho disponibles.
                    if (signature is not null) sig.MaxHeight(44).Image(signature).FitArea();
                    else sig.Height(44);
                });
                col.Item().LineHorizontal(0.8f);
                col.Item().PaddingTop(2).AlignCenter().Text(role).Bold().FontSize(9);
                col.Item().AlignCenter().Text(name.ToUpper(Es)).FontSize(9);
                if (!string.IsNullOrWhiteSpace(position))
                    col.Item().AlignCenter().Text(position).FontSize(8).FontColor(Colors.Grey.Darken1);
                col.Item().AlignCenter().Text(signedAt is null
                    ? "Fecha: ______________________"
                    : $"Fecha: {signedAt.Value.ToLocalTime():dd/MM/yyyy}")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            });
        }
    }

    private static void ComposeFooter(IContainer container, Acta acta, Company company)
    {
        container.PaddingTop(10).Row(row =>
        {
            row.RelativeItem().Text($"{company.Name}  ·  N.º: {acta.Number}")
                .FontSize(7.5f).FontColor(Colors.Grey.Darken1);
            row.RelativeItem().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(style => style.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        });
    }

    private static string ParseColor(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var value = hex.StartsWith('#') ? hex : $"#{hex}";
        return value.Length is 7 or 9 ? value : fallback;
    }

    /// <summary>
    /// Negro o blanco según cuál se lea mejor sobre el color elegido. Cada empresa configura
    /// su propio hex y un color claro con texto blanco encima quedaría ilegible al imprimir.
    /// </summary>
    private static string ContrastingTextColor(string hex)
    {
        var (r, g, b) = ToRgb(hex);
        var luminance = (0.299 * r + 0.587 * g + 0.114 * b) / 255;
        return luminance > 0.6 ? "#14181F" : "#FFFFFF";
    }

    private static (int R, int G, int B) ToRgb(string hex)
    {
        var value = hex.TrimStart('#');
        if (value.Length == 8) value = value[2..]; // descarta el canal alfa si viene incluido
        if (value.Length != 6) value = DefaultAccent.TrimStart('#');

        return (
            Convert.ToInt32(value[..2], 16),
            Convert.ToInt32(value.Substring(2, 2), 16),
            Convert.ToInt32(value.Substring(4, 2), 16));
    }
}
