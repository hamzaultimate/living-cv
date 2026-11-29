using Portfolio.Web.Services;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>A tool, not a check: set CV_PDF_PREVIEW_DIR to a folder and this writes one PNG per archetype preset so the layouts can be looked at.
/// With the variable unset it does nothing (and so passes without exercising anything).</summary>
public class CvPdfPreviewTests
{
    [Fact]
    public void WritesOnePngPerArchetype_WhenAskedTo()
    {
        var dir = Environment.GetEnvironmentVariable("CV_PDF_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
        Directory.CreateDirectory(dir);

        var presets = new (string Name, CvPdfStyle Style, string Accent)[]
        {
            ("showcase", CvPdfStyle.Showcase, "#1D4ED8"),
            ("credentials", CvPdfStyle.Credentials, "#115e59"),
            ("gallery", CvPdfStyle.Gallery, "#92320e"),
            ("results", CvPdfStyle.Results, "#15375c"),
        };
        foreach (var (name, style, accent) in presets)
        {
            var pages = new CvDocument(CvOutputTests.FullData(style, accent)).GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 110 });
            File.WriteAllBytes(Path.Combine(dir, $"cv-{name}.png"), pages.First());
        }
    }
}
