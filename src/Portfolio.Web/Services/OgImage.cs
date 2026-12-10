using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Portfolio.Web.Services;

/// <summary>Generates the 1200×630 Open Graph share image (name, role, domain, tagline) in the look of <see cref="OgStyle"/>.
/// The card is one page: every text line is capped with an ellipsis so long owner text cannot spill onto a second page.</summary>
public static class OgImage
{
    private const float Width = 1200f;
    private const float Height = 630f;
    private const float Band = 28f;

    public static byte[] Generate(string name, string title, string? domainLabel, string? tagline, OgStyle style, string accent) =>
        Pages(name, title, domainLabel, tagline, style, accent)[0];

    /// <summary>One PNG per rendered page. A correct card is always exactly one; tests assert that, so an overflow is caught
    /// rather than silently dropped by <see cref="Generate"/>.</summary>
    public static IReadOnlyList<byte[]> Pages(string name, string title, string? domainLabel, string? tagline, OgStyle style, string accent)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(Width, Height, Unit.Point); // at RasterDpi 72, points map 1:1 to pixels
                page.Content().Background(style.Background).Layers(layers =>
                {
                    switch (style.Decoration)
                    {
                        case OgDecoration.TopBar:
                            layers.Layer().AlignTop().LineHorizontal(Band).LineColor(accent);
                            break;
                        case OgDecoration.LeftBand:
                            layers.Layer().AlignLeft().LineVertical(Band).LineColor(accent);
                            break;
                    }

                    layers.PrimaryLayer().PaddingHorizontal(80).PaddingVertical(70).Column(col =>
                    {
                        if (!string.IsNullOrWhiteSpace(domainLabel))
                            col.Item().Text(domainLabel).FontFamily(PdfFonts.Stack).FontSize(20).FontColor(accent).ClampLines(1);
                        col.Item().PaddingTop(style.NameTop).Text(name).FontFamily(PdfFonts.Stack).FontSize(style.NameSize).Bold().FontColor(style.Ink).ClampLines(2);
                        if (style.Decoration == OgDecoration.UnderRule)
                            col.Item().PaddingTop(18).Width(96).LineHorizontal(5).LineColor(accent);
                        col.Item().PaddingTop(14).Text(title).FontFamily(PdfFonts.Stack).FontSize(30).FontColor(style.Muted).ClampLines(1);
                        if (!string.IsNullOrWhiteSpace(tagline))
                            col.Item().PaddingTop(40).Text(tagline).FontFamily(PdfFonts.Stack).FontSize(style.TaglineSize).FontColor(accent).ClampLines(2);
                    });
                });
            });
        });

        return document.GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 72 }).ToList();
    }
}
