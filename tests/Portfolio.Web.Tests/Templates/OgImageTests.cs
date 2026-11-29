using System.Buffers.Binary;
using Portfolio.Web.Services;
using QuestPDF.Infrastructure;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The share image: one 1200×630 page per card, however long the text, and a different card for each preset and accent.</summary>
public class OgImageTests
{
    static OgImageTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
    }

    private static readonly OgStyle[] All = [OgStyle.Showcase, OgStyle.Credentials, OgStyle.Gallery, OgStyle.Results];

    private static readonly (string Preset, OgStyle Style)[] Named =
        [("Showcase", OgStyle.Showcase), ("Credentials", OgStyle.Credentials), ("Gallery", OgStyle.Gallery), ("Results", OgStyle.Results)];

    private static IReadOnlyList<byte[]> Render(OgStyle style, string accent = "#1D4ED8", string name = "Casey Morgan", string role = "Specialist",
        string? domain = "OWNER.EXAMPLE", string? tagline = "A short tagline") =>
        OgImage.Pages(name, role, domain, tagline, style, accent);

    private static (int Width, int Height) SizeOf(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));

    [Fact]
    public void EveryPreset_DrawsOneValidPng_OfTheShareImageSize()
    {
        foreach (var style in All)
        {
            var pages = Render(style);

            var png = Assert.Single(pages);
            Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
            Assert.Equal((1200, 630), SizeOf(png));
        }
    }

    [Fact]
    public void Generate_ReturnsThePageThatPagesDraws()
    {
        Assert.Equal(Render(OgStyle.Gallery)[0], OgImage.Generate("Casey Morgan", "Specialist", "OWNER.EXAMPLE", "A short tagline", OgStyle.Gallery, "#1D4ED8"));
    }

    [Fact]
    public void ThePresets_DrawDifferentCards_ForTheSameText()
    {
        var cards = All.Select(s => Convert.ToBase64String(Render(s)[0])).ToList();

        Assert.Equal(4, cards.Distinct().Count());
    }

    [Fact]
    public void TheAccent_ChangesTheCard_OnEveryPreset()
    {
        foreach (var style in All)
            Assert.NotEqual(Render(style, "#1D4ED8")[0], Render(style, "#be123c")[0]);
    }

    [Fact]
    public void TheDecoration_IsDrawnInTheAccent_OnEveryDecoratedPreset()
    {
        // With no domain and no tagline no accent text is drawn, so only the decoration can make two accents differ.
        foreach (var (preset, style) in Named)
        {
            var first = Render(style, "#1D4ED8", domain: null, tagline: null)[0];
            var second = Render(style, "#be123c", domain: null, tagline: null)[0];

            if (style.Decoration == OgDecoration.None)
                Assert.True(first.SequenceEqual(second), $"{preset} has no decoration, so the accent must not change its card");
            else
                Assert.False(first.SequenceEqual(second), $"{preset} draws no {style.Decoration} in the accent: its card is the same for both accents");
        }
    }

    [Fact]
    public void WithNoDomainAndNoTagline_ItStillDrawsOnePage()
    {
        foreach (var style in All)
            Assert.Single(Render(style, domain: null, tagline: null));
    }

    [Fact]
    public void VeryLongText_StaysOnOneCard_OnEveryPreset()
    {
        var name = string.Join(' ', Enumerable.Repeat("Bartholomew-Alexandrovich", 6));
        var role = string.Join(' ', Enumerable.Repeat("Principal Distinguished Engineer", 8));
        var tagline = string.Join(' ', Enumerable.Repeat("Turning very long taglines into something that must still fit", 10));
        var domain = new string('W', 120) + ".EXAMPLE";

        foreach (var style in All)
            Assert.Single(Render(style, name: name, role: role, domain: domain, tagline: tagline));
    }

    [Fact]
    public void Text_WithManyLineBreaks_StaysOnOneCard_OnEveryPreset()
    {
        var lines = string.Join("\n", Enumerable.Repeat("Line of owner text", 12));
        var domain = "OWNER\nEXAMPLE\nSECOND\nTHIRD";

        foreach (var style in All)
            Assert.Single(Render(style, name: lines, role: lines, domain: domain, tagline: lines));
    }
}
