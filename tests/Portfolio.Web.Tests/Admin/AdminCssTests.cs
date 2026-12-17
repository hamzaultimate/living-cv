using System.Text.RegularExpressions;
using Xunit;

namespace Portfolio.Web.Tests.Admin;

/// <summary>admin.css is one hand-written file; its tokens must keep a light and a dark value, and the old tokens must stay.</summary>
public class AdminCssTests
{
    private static string Css()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Portfolio.Web", "wwwroot", "css", "admin.css"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir.FullName, "src", "Portfolio.Web", "wwwroot", "css", "admin.css"));
    }

    private static (string Light, string Dark) Blocks(string css)
    {
        var dark = Regex.Match(css, @"@media \(prefers-color-scheme: dark\) \{\s*:root \{(.*?)\}\s*\}", RegexOptions.Singleline);
        Assert.True(dark.Success, "the dark :root block is missing");
        var light = Regex.Match(css, @"^:root \{(.*?)\}", RegexOptions.Singleline | RegexOptions.Multiline);
        Assert.True(light.Success, "the light :root block is missing");
        return (light.Groups[1].Value, dark.Groups[1].Value);
    }

    [Theory]
    [InlineData("--adm-menu-bg")]
    [InlineData("--adm-warn-bg")]
    [InlineData("--adm-warn-text")]
    [InlineData("--adm-shadow")]
    public void EveryNewColourAndShadowToken_HasALightAndADarkValue(string token)
    {
        var (light, dark) = Blocks(Css());

        Assert.Contains(token + ":", light);
        Assert.Contains(token + ":", dark);
    }

    [Theory]
    [InlineData("--adm-space-1")]
    [InlineData("--adm-space-2")]
    [InlineData("--adm-space-3")]
    [InlineData("--adm-space-4")]
    [InlineData("--adm-space-5")]
    [InlineData("--adm-space-6")]
    [InlineData("--adm-radius")]
    [InlineData("--adm-radius-sm")]
    public void TheSpacingScaleAndRadii_AreDeclared(string token) => Assert.Contains(token + ":", Blocks(Css()).Light);

    [Theory]
    [InlineData("--adm-bg")]
    [InlineData("--adm-surface")]
    [InlineData("--adm-text")]
    [InlineData("--adm-muted")]
    [InlineData("--adm-border")]
    [InlineData("--adm-accent")]
    [InlineData("--adm-ok-bg")]
    [InlineData("--adm-error-bg")]
    public void TheExistingColourTokens_AreKept_InBothSchemes(string token)
    {
        var (light, dark) = Blocks(Css());

        Assert.Contains(token + ":", light);
        Assert.Contains(token + ":", dark);
    }

    [Theory]
    [InlineData(".adm-split")]
    [InlineData(".adm-attention")]
    [InlineData(".adm-pagehead")]
    [InlineData(".adm-menu")]
    public void TheNewShellPieces_AreStyled(string selector) => Assert.Contains(selector + " {", Css());

    [Fact]
    public void TheRailLink_IsHiddenWhileTheMenuIsExpanded_WithEnoughSpecificityToBeatTheMenuLinkRule()
    {
        // ".adm .adm-menu-link" sets display:flex; a bare ".adm-menu-rail" would lose to it and every parent would show twice.
        var css = Css();

        Assert.Contains(".adm .adm-menu-rail { display: none; }", css);
        Assert.Contains(".adm-shell[data-menu=\"collapsed\"] .adm-menu-rail { display: flex; }", css);
    }

    [Fact]
    public void OnNarrowScreens_TheCollapseButtonIsHidden_WithEnoughSpecificityToBeatTheMenuLinkRule() =>
        Assert.Contains(".adm .adm-menu-toggle { display: none; }", Css()); // a bare ".adm-menu-toggle" loses to ".adm .adm-menu-link { display: flex }"

    [Fact]
    public void TheNarrowOverlay_StretchesTopToBottom_InsteadOfShrinkingToItsContent() =>
        // The wide menu is "align-self: start"; a fixed overlay inherits that and would stop at its last link with the page showing beneath it.
        Assert.Matches(@"\.adm-shell\.adm-js \.adm-menu \{[^}]*align-self: stretch;", Css());

    [Fact]
    public void TheMenuFooter_StaysInView_WhenTheMenuItselfScrolls() =>
        Assert.Matches(@"\.adm-menu-foot \{[^}]*position: sticky;[^}]*bottom: 0;", Css());

    [Fact]
    public void TheRail_OnlyStopsScrolling_WhereThereIsRoomForItsTooltips()
    {
        // A rail that cannot scroll cuts off its lower icons on a short screen (a landscape phone). Its tooltips need overflow to be visible, so only taller screens get that.
        var css = Css();

        Assert.Matches(@"@media \(min-width: 40\.0625rem\) and \(min-height: 34rem\) \{\s*\.adm-shell\[data-menu=""collapsed""\] \.adm-menu \{ overflow: visible; \}", css);
        Assert.DoesNotMatch(@"\.adm-shell\[data-menu=""collapsed""\] \.adm-menu \{ overflow: visible; padding-inline", css);
    }

    [Fact]
    public void TheOldDashboardTileStyles_AreGone() => Assert.DoesNotContain(".adm-tile", Css());

    [Fact]
    public void TheMotionAndColourSchemeHandling_IsKept()
    {
        var css = Css();

        Assert.Contains("prefers-reduced-motion: reduce", css);
        Assert.Contains("prefers-color-scheme: dark", css);
    }

    [Fact]
    public void NoRuleReachesForAnInlineOnlyFeature_TheAdminCspForbids()
    {
        // style-src 'self' means a stylesheet is the only source of style; an @import of another origin would be refused, so none may be added.
        Assert.DoesNotMatch(@"@import\s+url\(\s*['""]?https?:", Css());
    }

    private static double Luminance(string hex)
    {
        double Lin(int v) { var c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var n = Convert.ToInt32(hex.TrimStart('#'), 16);
        return 0.2126 * Lin(n >> 16 & 255) + 0.7152 * Lin(n >> 8 & 255) + 0.0722 * Lin(n & 255);
    }

    private static double Ratio(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static string Token(string block, string name) => Regex.Match(block, Regex.Escape(name) + @":\s*(#[0-9a-fA-F]{6})").Groups[1].Value;

    [Fact]
    public void TheFocusedSkipLink_IsReadable_InBothThemes()
    {
        var css = Css();
        // The label colour must be set where it beats `.adm a { color: var(--adm-accent) }`, or it matches the background.
        Assert.Matches(@"\.adm a\.adm-skip \{ color: var\(--adm-accent-text\); \}", css);
        Assert.Matches(@"\.adm-skip \{[^}]*background: var\(--adm-accent\)", css);

        var (light, dark) = Blocks(css);
        Assert.True(Ratio(Token(light, "--adm-accent"), Token(light, "--adm-accent-text")) >= 4.5, "light skip link contrast");
        Assert.True(Ratio(Token(dark, "--adm-accent"), Token(dark, "--adm-accent-text")) >= 4.5, "dark skip link contrast");
    }

    [Fact]
    public void TheTableFoldsAt840px_SoItNeverOverflowsTheCard_AndShowsColumnLabels()
    {
        var css = Css();
        Assert.Matches(@"@media \(max-width: 52\.5rem\) \{\s*\.adm-table thead \{ position: absolute", css);
        Assert.Contains(".adm-table td[data-label]::before { content: attr(data-label)", css);
    }
}
