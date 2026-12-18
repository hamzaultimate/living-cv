using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The one six-digit hex check shared by the template validator, the template view and the share image. A regex ending in <c>$</c>
/// accepts a trailing newline; these tests pin the stricter rule at the helper and at each of the three places that use it.</summary>
public class HexColourTests
{
    [Theory]
    [InlineData("#aabbcc")]
    [InlineData("#AABBCC")]
    [InlineData("#0f172a")]
    [InlineData("#1D4ED8")]
    [InlineData("#000000")]
    [InlineData("#fFfFfF")]
    public void IsValid_AcceptsSixDigitHex(string value) => Assert.True(HexColour.IsValid(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("aabbcc")]
    [InlineData("#aabbc")]
    [InlineData("#aabbccd")]
    [InlineData("#aabbcg")]
    [InlineData("#aabbcc\n")]
    [InlineData("#aabbcc\r\n")]
    [InlineData("#aabbcc ")]
    [InlineData(" #aabbcc")]
    [InlineData("\n#aabbcc")]
    [InlineData("#aabbcc\0")]
    [InlineData("#abc")]
    [InlineData("red")]
    [InlineData("#aabbcc;}")]
    [InlineData("#ａａｂｂｃｃ")] // full-width letters are not ASCII hex digits
    [InlineData("#٠٠٠٠٠٠")]      // Arabic-Indic digits are not ASCII hex digits
    public void IsValid_RefusesEverythingElse(string? value) => Assert.False(HexColour.IsValid(value));

    [Fact]
    public void OgStyle_NeverDraws_AColourWithATrailingNewline()
    {
        // Falls back to the default accent instead of using the junk value as the start colour.
        Assert.Equal(OgStyle.Credentials.AccentFor(CvSections.DefaultAccent, null), OgStyle.Credentials.AccentFor("#115e59\n", null));
        Assert.Equal(OgStyle.Showcase.AccentFor(CvSections.DefaultAccent, null), OgStyle.Showcase.AccentFor(CvSections.DefaultAccent, "#2dd4bf\n"));
        Assert.Equal("#115e59", OgStyle.Credentials.AccentFor("#115e59", null)); // the valid value is unchanged
    }

    [Fact]
    public void TemplateView_SkipsATone_WithATrailingNewline()
    {
        var definition = CvManifestTests.Load("software");
        definition.Theme.Accents[0].Light.Strong = "#aabbcc\n";
        var site = new SiteOptions { TemplateKey = "software", OwnerName = "Casey Morgan", Role = "Specialist", Summary = "A summary.", AccentColor = definition.Theme.Accents[0].Key };
        var view = new TemplateView(site, definition, Array.Empty<ResolvedSection>(), isPreview: false);

        Assert.Equal("#1D4ED8", view.CvAccent); // the template's own colour, not the junk tone
        Assert.Null(view.AccentStyle);          // a stylesheet is never built from a value that is not exactly #rrggbb
    }

    [Fact]
    public void TemplateValidator_RefusesATrailingNewline_InEveryColourItChecks()
    {
        var t = CvManifestTests.Load("software");
        t.Theme.ThemeColor = "#0f172a\n";
        t.Copy.Cv.Accent = "#1d4ed8\n";
        t.Theme.Accents[0].Dark.Accent = "#2dd4bf\n";

        var errors = TemplateValidator.Validate(t, "software");

        Assert.Contains(errors, e => e.StartsWith("theme.themeColor"));
        Assert.Contains(errors, e => e.StartsWith("copy.cv.accent"));
        Assert.Contains(errors, e => e.Contains("dark.accent"));
    }

    [Fact]
    public void TemplateValidator_AcceptsTheShippedColours()
    {
        Assert.Empty(TemplateValidator.Validate(CvManifestTests.Load("software"), "software"));
    }
}
