using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The four share-image presets, one per layout archetype, and the accent each one draws.</summary>
public class OgStyleTests
{
    private static string TemplatesDir => Path.Combine(AppContext.BaseDirectory, "Templates");
    private static readonly OgStyle[] All = [OgStyle.Showcase, OgStyle.Credentials, OgStyle.Gallery, OgStyle.Results];

    [Fact]
    public void For_GivesEachKnownArchetypeItsOwnPreset()
    {
        Assert.Equal(OgStyle.Showcase, OgStyle.For(Archetypes.Showcase));
        Assert.Equal(OgStyle.Credentials, OgStyle.For(Archetypes.Credentials));
        Assert.Equal(OgStyle.Gallery, OgStyle.For(Archetypes.Gallery));
        Assert.Equal(OgStyle.Results, OgStyle.For(Archetypes.Results));
        Assert.Equal(Archetypes.Known.Count, All.Length); // a new archetype needs a preset and a line above
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-archetype")]
    public void For_FallsBackToShowcase_ForAnythingElse(string? archetype)
    {
        Assert.Equal(OgStyle.Showcase, OgStyle.For(archetype));
    }

    [Fact]
    public void TheFourPresets_AreAllDifferent()
    {
        Assert.Equal(4, All.Distinct().Count());
    }

    [Fact]
    public void Showcase_IsTheDarkCard_AndTheOthersAreLight()
    {
        Assert.True(OgStyle.Showcase.Dark);
        Assert.Equal("#0B0F14", OgStyle.Showcase.Background);
        Assert.Equal(OgDecoration.None, OgStyle.Showcase.Decoration);
        Assert.All(All.Skip(1), s => Assert.False(s.Dark));
    }

    [Fact]
    public void Contrast_MatchesTheKnownExtremes()
    {
        Assert.Equal(21.0, OgStyle.Contrast("#000000", "#FFFFFF"), 1);
        Assert.Equal(1.0, OgStyle.Contrast("#336699", "#336699"), 3);
        Assert.Equal(OgStyle.Contrast("#0B0F14", "#FFFFFF"), OgStyle.Contrast("#FFFFFF", "#0B0F14")); // order does not matter
    }

    [Fact]
    public void AccentFor_ALightCard_KeepsTheCvAccentExactly_WhenItAlreadyReads()
    {
        Assert.Equal("#115e59", OgStyle.Credentials.AccentFor("#115e59", null));
        Assert.Equal("#115e59", OgStyle.Credentials.AccentFor("#115e59", "#2dd4bf")); // the dark tone is for the dark card only
    }

    [Fact]
    public void AccentFor_ALightCard_DarkensAnAccentThatIsTooPale()
    {
        var drawn = OgStyle.Results.AccentFor("#fde68a", null);

        Assert.NotEqual("#fde68a", drawn);
        Assert.True(OgStyle.Contrast(drawn, OgStyle.Results.Background) >= 4.5);
    }

    [Fact]
    public void AccentFor_TheDarkCard_LightensThePrintAccent()
    {
        var drawn = OgStyle.Showcase.AccentFor("#1D4ED8", null);

        Assert.NotEqual("#1D4ED8", drawn);
        Assert.True(OgStyle.Contrast(drawn, OgStyle.Showcase.Background) >= 4.5);
        Assert.Equal(drawn, OgStyle.Showcase.AccentFor("#1D4ED8", null)); // deterministic
    }

    [Fact]
    public void AccentFor_TheDarkCard_UsesThePickedDarkTone_WhenItReads()
    {
        Assert.Equal("#a78bfa", OgStyle.Showcase.AccentFor("#5b21b6", "#a78bfa"));
    }

    [Fact]
    public void AccentFor_TheDarkCard_IgnoresAPickedToneThatIsItselfTooDark()
    {
        var drawn = OgStyle.Showcase.AccentFor("#1D4ED8", "#101010");

        Assert.NotEqual("#101010", drawn);
        Assert.True(OgStyle.Contrast(drawn, OgStyle.Showcase.Background) >= OgStyle.MinContrast);
    }

    [Theory]
    [InlineData("not a colour")]
    [InlineData("")]
    [InlineData("#12345")]
    public void AccentFor_NeverDrawsJunk(string junk)
    {
        foreach (var style in All)
        {
            var drawn = style.AccentFor(junk, junk);
            Assert.Matches("^#[0-9a-fA-F]{6}$", drawn);
            Assert.True(OgStyle.Contrast(drawn, style.Background) >= 4.5);
        }
    }

    [Fact]
    public void EveryPreset_HasReadableNameAndRoleColours()
    {
        foreach (var style in All)
        {
            Assert.True(OgStyle.Contrast(style.Ink, style.Background) >= 4.5, $"{style.Background}: name colour");
            Assert.True(OgStyle.Contrast(style.Muted, style.Background) >= 4.5, $"{style.Background}: role colour");
        }
    }

    public static TheoryData<string> ShippedKeys => TemplateOnboardingManifestTests.ShippedKeys;

    [Theory]
    [MemberData(nameof(ShippedKeys))]
    public void EveryShippedTemplate_DrawsAReadableAccent_WithNoneAndWithEachOfferedAccentPicked(string key)
    {
        var resolver = new TemplateResolver(new TemplateCatalog(TemplatesDir));
        var offered = resolver.Resolve(new SiteOptions { TemplateKey = key }).Definition.Theme.Accents.Select(a => a.Key).Prepend(null).ToList();

        foreach (var pick in offered)
        {
            var view = resolver.Resolve(new SiteOptions { TemplateKey = key, AccentColor = pick });
            var style = OgStyle.For(view.Archetype);
            var drawn = style.AccentFor(view.CvAccent, view.Accent?.Dark.Accent);

            Assert.True(OgStyle.Contrast(drawn, style.Background) >= 4.5, $"{key} / {pick ?? "no pick"}: {drawn} on {style.Background}");
        }
    }
}
