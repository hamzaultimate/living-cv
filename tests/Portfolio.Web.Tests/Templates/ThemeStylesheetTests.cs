using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>
/// Themes are CSS variables only, shipped in the one compiled stylesheet. These tests read the sources and the generated
/// wwwroot/css/app.css (rebuilt by every build), so a theme or a utility class that never reached the stylesheet fails here.
/// </summary>
public class ThemeStylesheetTests
{
    private static readonly string Web = Path.Combine(RepoRoot(), "src", "Portfolio.Web");

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Portfolio.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static string Css => File.ReadAllText(Path.Combine(Web, "wwwroot", "css", "app.css"));

    private static IEnumerable<(string Key, string Theme)> Themes() =>
        Directory.EnumerateDirectories(Path.Combine(Web, "Templates")).Where(d => !Path.GetFileName(d).StartsWith('_'))
            .Select(d => JsonDocument.Parse(File.ReadAllText(Path.Combine(d, "template.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }).RootElement)
            .Where(r => r.TryGetProperty("theme", out var t) && t.TryGetProperty("default", out var d) && !string.IsNullOrWhiteSpace(d.GetString()))
            .Select(r => (r.GetProperty("key").GetString()!, r.GetProperty("theme").GetProperty("default").GetString()!));

    private static readonly string[] Tokens = ["bg", "surface", "surface-2", "border", "text", "muted", "accent", "accent-strong"];

    private static Dictionary<string, (int R, int G, int B)> Block(string themeCss, string theme, string mode)
    {
        var match = Regex.Match(themeCss, $@":root\[data-template=""{Regex.Escape(theme)}""\]\[data-theme=""{mode}""\]\s*\{{(?<body>[^}}]*)\}}");
        Assert.True(match.Success, $"Theme '{theme}' has no {mode} block.");
        var values = new Dictionary<string, (int, int, int)>();
        foreach (Match m in Regex.Matches(match.Groups["body"].Value, @"--c-(?<name>[a-z0-9-]+):\s*(?<r>\d+)\s+(?<g>\d+)\s+(?<b>\d+);"))
            values[m.Groups["name"].Value] = (int.Parse(m.Groups["r"].Value), int.Parse(m.Groups["g"].Value), int.Parse(m.Groups["b"].Value));
        foreach (var token in Tokens) Assert.True(values.ContainsKey(token), $"Theme '{theme}' {mode} lacks --c-{token}.");
        return values;
    }

    private static double Luminance((int R, int G, int B) c)
    {
        static double Channel(int v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast((int R, int G, int B) a, (int R, int G, int B) b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    [Fact]
    public void EveryTemplateTheme_HasAStylesheet_ImportedByTheBuild_WithBothColourModes()
    {
        var themes = Themes().ToList();
        Assert.NotEmpty(themes);
        var app = File.ReadAllText(Path.Combine(Web, "Styles", "app.css"));

        foreach (var (key, theme) in themes)
        {
            var file = Path.Combine(Web, "Styles", "themes", theme + ".css");
            Assert.True(File.Exists(file), $"{key}: Styles/themes/{theme}.css is missing.");
            Assert.Contains($"@import \"./themes/{theme}.css\";", app);
            var css = File.ReadAllText(file);
            Block(css, theme, "dark");
            Block(css, theme, "light");
            Assert.DoesNotMatch(@"\.[a-z]", Regex.Replace(css, @"/\*.*?\*/|""[^""]*""|\d+\.\d+", "", RegexOptions.Singleline));
        }
    }

    [Fact]
    public void EveryThemeStylesheet_IsReferencedByATemplate()
    {
        var used = Themes().Select(t => t.Theme).ToHashSet();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Web, "Styles", "themes"), "*.css"))
            Assert.Contains(Path.GetFileNameWithoutExtension(file), used);
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void ThemeColours_MeetBodyTextContrast(string mode)
    {
        foreach (var (key, theme) in Themes())
        {
            var c = Block(File.ReadAllText(Path.Combine(Web, "Styles", "themes", theme + ".css")), theme, mode);
            foreach (var foreground in new[] { "text", "muted", "accent", "accent-strong" })
                foreach (var background in new[] { "bg", "surface", "surface-2" })
                    Assert.True(Contrast(c[foreground], c[background]) >= 4.5,
                        $"{key} {mode}: {foreground} on {background} is {Contrast(c[foreground], c[background]):F2}:1, below 4.5:1.");
            // The preview banner and primary buttons put the page background on the accent colour.
            Assert.True(Contrast(c["bg"], c["accent"]) >= 4.5, $"{key} {mode}: bg on accent is below 4.5:1.");
        }
    }

    /// <summary>The base look on <c>:root</c> in Styles/app.css, which Software uses (it has no theme block).</summary>
    private static Dictionary<string, (int R, int G, int B)> BaseBlock(string mode)
    {
        var selector = mode == "dark" ? @":root, :root\[data-theme=""dark""\]" : @":root\[data-theme=""light""\]";
        var match = Regex.Match(File.ReadAllText(Path.Combine(Web, "Styles", "app.css")), selector + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"The base look has no {mode} block.");
        return Regex.Matches(match.Groups["body"].Value, @"--c-(?<name>[a-z0-9-]+):\s*(?<r>\d+)\s+(?<g>\d+)\s+(?<b>\d+);")
            .ToDictionary(m => m.Groups["name"].Value, m => (int.Parse(m.Groups["r"].Value), int.Parse(m.Groups["g"].Value), int.Parse(m.Groups["b"].Value)));
    }

    /// <summary>A translucent colour painted over an opaque one, as the browser shows it.</summary>
    private static (int R, int G, int B) Over((int R, int G, int B) top, double alpha, (int R, int G, int B) under) =>
        ((int)Math.Round(alpha * top.R + (1 - alpha) * under.R), (int)Math.Round(alpha * top.G + (1 - alpha) * under.G), (int)Math.Round(alpha * top.B + (1 - alpha) * under.B));

    /// <summary>One way the stylesheet paints text on a translucent accent: the text token and the tint's opacity (0..1).</summary>
    internal readonly record struct TintTreatment(string Rule, string State, string TextToken, double Alpha);

    /// <summary>
    /// Reads Styles/app.css for the components that put text on a tint of the accent (.btn-primary, the active .filter-chip, .badge-earned),
    /// so the checks follow whatever the stylesheet says: the resting state and, where the rule has one, the hover state.
    /// </summary>
    internal static List<TintTreatment> TintTreatments()
    {
        var app = File.ReadAllText(Path.Combine(Web, "Styles", "app.css"));
        var found = new List<TintTreatment>();
        foreach (var rule in new[] { ".btn-primary", ".filter-chip.is-active", ".badge-earned" })
        {
            var m = Regex.Match(app, Regex.Escape(rule) + @"\s*\{\s*@apply\s+(?<body>[^;}]*);");
            Assert.True(m.Success, $"Styles/app.css has no @apply rule for {rule}.");
            var tokens = m.Groups["body"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string? Find(string pattern) => tokens.Select(t => Regex.Match(t, "^" + pattern + "$")).FirstOrDefault(x => x.Success)?.Value;
            var text = Find(@"text-accent(-strong)?") ?? throw new InvalidOperationException($"{rule} sets no text-accent colour.");
            var tint = Find(@"bg-accent/\d+") ?? throw new InvalidOperationException($"{rule} sets no accent tint.");
            found.Add(new(rule, "rest", text, double.Parse(tint[(tint.IndexOf('/') + 1)..], CultureInfo.InvariantCulture) / 100));
            var hoverTint = Find(@"hover:bg-accent/\d+");
            var hoverText = Find(@"hover:text-accent(-strong)?");
            if (hoverTint is not null || hoverText is not null)
                found.Add(new(rule, "hover", hoverText?["hover:".Length..] ?? text,
                    hoverTint is null ? found[^1].Alpha : double.Parse(hoverTint[(hoverTint.IndexOf('/') + 1)..], CultureInfo.InvariantCulture) / 100));
        }
        Assert.Contains(found, t => t.Rule == ".btn-primary" && t.State == "hover");
        return found;
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void AccentText_OnTheAccentTint_MeetsBodyTextContrast(string mode)
    {
        var looks = Themes().Select(t => (t.Key, Colours: Block(File.ReadAllText(Path.Combine(Web, "Styles", "themes", t.Theme + ".css")), t.Theme, mode)))
            .Prepend(("software", BaseBlock(mode)));
        var low = new List<string>();
        foreach (var (key, c) in looks)
            // The tinted components sit on the page background, a card or a raised surface (surface-2), at rest and on hover.
            foreach (var t in TintTreatments())
                foreach (var background in new[] { "bg", "surface", "surface-2" })
                {
                    var text = c[t.TextToken["text-".Length..]];
                    var ratio = Contrast(text, Over(c["accent"], t.Alpha, c[background]));
                    if (ratio < 4.5)
                        low.Add($"{key} {mode}: {t.Rule} {t.State}: {t.TextToken} on accent/{t.Alpha * 100:0} over {background} is {ratio:F2}:1, below 4.5:1.");
                }
        Assert.True(low.Count == 0, string.Join(Environment.NewLine, low));
    }

    [Fact]
    public void TheTintTreatments_AreTheOnesTheContrastChecksAssume()
    {
        // Guards the parser above: if the rules change shape, the checks must still see the resting and the hover state.
        var treatments = TintTreatments();
        Assert.Equal(3, treatments.Select(t => t.Rule).Distinct().Count());
        Assert.All(treatments, t => Assert.InRange(t.Alpha, 0.01, 0.6));
    }

    /// <summary>
    /// A translucent accent is below 4.5:1 on the light surfaces of most themes, so text uses the accent at full strength.
    /// Variant prefixes (hover:, focus:, group-hover: ...) count: a state that sets translucent text is as much a failure as the resting state.
    /// Covers the public pages and the @apply rules in the stylesheets.
    /// </summary>
    [Fact]
    public void NoPublicPage_SetsTextInATranslucentAccent()
    {
        var pages = Path.Combine(Web, "Pages");
        var offenders = Directory.EnumerateFiles(pages, "*.cshtml", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(Path.Combine(pages, "Admin"), StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<(?!svg\b)\w+\b[^>]*\bclass=""[^""]*(?<![\w-])text-accent(-strong)?/\d+[^""]*""[^>]*>")
                .Select(m => $"{Path.GetRelativePath(pages, f)}: {m.Value}"))
            .ToList();
        var styles = Path.Combine(Web, "Styles");
        offenders.AddRange(Directory.EnumerateFiles(styles, "*.css", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"@apply[^;}]*(?<![\w-])text-accent(-strong)?/\d+[^;}]*;")
                .Select(m => $"{Path.GetRelativePath(Web, f)}: {m.Value}")));
        Assert.True(offenders.Count == 0, "Text set in a translucent accent:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void TheGeneratedStylesheet_ContainsEveryThemeAndTheVariableDrivenFontsAndRadii()
    {
        var css = Css;

        foreach (var (_, theme) in Themes())
        {
            Assert.Matches($@"\[data-template=[""']?{Regex.Escape(theme)}[""']?\]\[data-theme=[""']?dark", css);
            Assert.Matches($@"\[data-template=[""']?{Regex.Escape(theme)}[""']?\]\[data-theme=[""']?light", css);
        }
        // Software keeps its fonts and radii as the fallback of each variable, so it looks as it always did.
        Assert.Contains("var(--font-display,\"Space Grotesk\")", css);
        Assert.Contains("var(--font-sans,Inter)", css);
        Assert.Contains("var(--font-mono,\"JetBrains Mono\")", css);
        Assert.Contains(".rounded-lg{border-radius:var(--radius-lg,.5rem)}", css);
        Assert.Contains(".rounded-md{border-radius:var(--radius-md,.375rem)}", css);
    }

    [Fact]
    public void EveryThemeDarkBlock_AlsoAppliesWhenThePageHasNoDataTheme()
    {
        var css = Css;

        foreach (var (key, theme) in Themes())
        {
            var source = File.ReadAllText(Path.Combine(Web, "Styles", "themes", theme + ".css"));
            // The base look treats dark as the default, so a themed page without data-theme must not fall back to the base colours.
            Assert.Matches($@":root\[data-template=""{Regex.Escape(theme)}""\],\s*:root\[data-template=""{Regex.Escape(theme)}""\]\[data-theme=""dark""\]\s*\{{", source);
            Assert.Matches($@"\[data-template=[""']?{Regex.Escape(theme)}[""']?\],:root\[data-template=[""']?{Regex.Escape(theme)}[""']?\]\[data-theme=[""']?dark", css);
        }
    }

    [Fact]
    public void TheBaseLookIsStillDefinedOnRoot_SoSoftwareNeedsNoThemeBlock()
    {
        var css = Css;

        Assert.Contains("--c-bg:11 15 20", css);
        Assert.Contains("--c-accent:96 165 250", css);
        Assert.DoesNotContain("data-template=software", css);
    }

    /// <summary>The Tailwind scan covers Pages/**, so every utility the new layout, blocks and preview banner use must be in the compiled sheet.</summary>
    [Fact]
    public void EveryClassUsedByTheTemplateLayouts_IsInTheGeneratedStylesheet()
    {
        var css = Css;
        var files = Directory.EnumerateFiles(Path.Combine(Web, "Pages", "Shared", "Layouts"), "*.cshtml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Web, "Pages", "Shared", "Blocks"), "*.cshtml"))
            .Append(Path.Combine(Web, "Pages", "Shared", "_Layout.cshtml"))
            .ToList();
        Assert.True(files.Count >= 6);

        // Marker classes have no rule of their own, and a few classes are only ever set by script.
        var markers = new HashSet<string> { "group", "peer" };
        var missing = new SortedSet<string>();
        var checkedClasses = 0;
        foreach (var file in files)
            foreach (Match attr in Regex.Matches(File.ReadAllText(file), @"\bclass=""([^""@]*)"""))
                foreach (var token in attr.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (markers.Contains(token) || token.StartsWith("group/", StringComparison.Ordinal)) continue;
                    checkedClasses++;
                    var selector = "." + Regex.Replace(token, @"([^a-zA-Z0-9_-])", @"\$1");
                    selector = selector.Replace(@"\,", @"\2c "); // Tailwind writes a comma inside an arbitrary value as a hex escape
                    if (!css.Contains(selector, StringComparison.Ordinal)) missing.Add($"{Path.GetFileName(file)}: {token}");
                }

        Assert.True(checkedClasses > 150, "Expected to check the classes of several layout files.");
        Assert.True(missing.Count == 0, "Classes missing from wwwroot/css/app.css (Tailwind did not generate them):" + Environment.NewLine + string.Join(Environment.NewLine, missing));
    }
}
