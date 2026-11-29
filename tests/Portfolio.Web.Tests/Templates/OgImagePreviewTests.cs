using Portfolio.Web.Services;
using QuestPDF.Infrastructure;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>A tool, not a check: set OG_PREVIEW_DIR to a folder and this writes, for each archetype preset, a normal card and a long-text card so they
/// can be looked at. With the variable unset it does nothing (and so passes without exercising anything).</summary>
public class OgImagePreviewTests
{
    [Fact]
    public void WritesTwoCardsPerArchetype_WhenAskedTo()
    {
        var dir = Environment.GetEnvironmentVariable("OG_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
        Directory.CreateDirectory(dir);

        // The print accent each archetype's first template ships with.
        var presets = new (string Name, OgStyle Style, string CvAccent)[]
        {
            ("showcase", OgStyle.Showcase, "#1D4ED8"),
            ("credentials", OgStyle.Credentials, "#115e59"),
            ("gallery", OgStyle.Gallery, "#92320e"),
            ("results", OgStyle.Results, "#15375c"),
        };
        foreach (var (name, style, cvAccent) in presets)
        {
            var accent = style.AccentFor(cvAccent, null);
            File.WriteAllBytes(Path.Combine(dir, $"og-{name}.png"),
                OgImage.Generate("Casey Morgan", "Staff Engineer", "CASEY.EXAMPLE", "Ships calm, observable systems", style, accent));
            File.WriteAllBytes(Path.Combine(dir, $"og-{name}-long.png"),
                OgImage.Generate(
                    "Bartholomew Alexandrovich-Montgomery the Third of Lower Marlborough",
                    "Principal Distinguished Engineer and Head of Platform Reliability Engineering",
                    "A-VERY-LONG-PORTFOLIO-DOMAIN-NAME-FOR-TESTING.EXAMPLE",
                    "Turning very long taglines into something that has to be cut off at two lines or the card breaks apart at the bottom edge",
                    style, accent));
        }
    }
}
