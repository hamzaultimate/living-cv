using System.Net;
using System.Text.RegularExpressions;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>What the accessibility audit of the public pages found, checked on the markup a freshly published site with the template's sample content renders.</summary>
public class PublicAccessibilityTests
{
    private static async Task<(AdminApp App, HttpClient Visitor)> PublishedAsync(string key)
    {
        var app = new AdminApp();
        var owner = await WizardFlow.FirstRunClientAsync(app);
        await WizardFlow.PickTemplateAsync(owner, key);
        await WizardFlow.SaveBasicsAsync(owner);
        Assert.Equal("/admin", WizardFlow.Where(await WizardFlow.PublishAsync(owner, WizardFlow.ReviewFields(content: StarterChoice.Sample))));
        return (app, app.NewClient());
    }

    private static string? Attr(string tag, string attr) =>
        Regex.Match(tag, $@"\s{attr}=""([^""]*)""").Groups[1] is { Success: true } g ? WebUtility.HtmlDecode(g.Value) : null;

    /// <summary>Lower-case words and numbers, the way a label is compared with a name (symbols and punctuation dropped).</summary>
    private static List<string> Words(string text) =>
        Regex.Matches(WebUtility.HtmlDecode(text).ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value).ToList();

    private static bool ContainsInOrder(List<string> name, List<string> label) =>
        Enumerable.Range(0, Math.Max(0, name.Count - label.Count + 1)).Any(i => label.Select((w, j) => name[i + j] == w).All(x => x));

    public static TheoryData<string> AllKeys => new([.. ArchetypeTemplateFlowTests.Keys, "software"]);

    /// <summary>The wizard leaves the About headline empty (the sample content has none), and an empty heading tells a screen reader and a search engine nothing.</summary>
    [Theory]
    [MemberData(nameof(AllKeys))]
    public async Task TheAboutPage_HasExactlyOneHeadingOfLevelOne_AndItIsNotEmpty(string key)
    {
        var (app, visitor) = await PublishedAsync(key);
        using var _ = app;
        var html = await visitor.GetStringAsync("/about");

        var headings = Regex.Matches(html, @"<h1\b[^>]*>(?<text>.*?)</h1>", RegexOptions.Singleline);
        Assert.True(headings.Count == 1, $"{key} /about: {headings.Count} <h1> elements.");
        var text = WebUtility.HtmlDecode(Regex.Replace(headings[0].Groups["text"].Value, "<[^>]+>", "")).Trim();
        Assert.False(text.Length == 0, $"{key} /about: the <h1> is empty: {headings[0].Value}");
    }

    /// <summary>The other branch of the same page: once the owner has saved a headline in the About editor, it is the one <h1>, and "About" is only the small label above it.</summary>
    [Theory]
    [InlineData("software")]
    [InlineData("education")]
    public async Task TheAboutPage_ShowsTheOwnersHeadlineAsItsOneHeading_WhenThereIsOne(string key)
    {
        var app = new AdminApp();
        using var _ = app;
        var owner = await ContentFlow.BlankSiteAsync(app, key);
        const string headline = "Nurse & teacher, in Leeds";
        var save = await ProfileFlow.PostAsync(owner, ProfileFlow.About, ProfileFlow.AboutFields(headline));
        Assert.Equal(ProfileFlow.About, WizardFlow.Where(save));

        var html = await app.NewClient().GetStringAsync("/about");

        var headings = Regex.Matches(html, @"<h1\b[^>]*>(?<text>.*?)</h1>", RegexOptions.Singleline);
        Assert.True(headings.Count == 1, $"{key} /about: {headings.Count} <h1> elements.");
        var text = WebUtility.HtmlDecode(Regex.Replace(headings[0].Groups["text"].Value, "<[^>]+>", "")).Trim();
        Assert.Equal(headline, text);
        Assert.NotEqual("About", text);
        Assert.Matches(@"<p\b[^>]*>\s*About\s*</p>", html); // the label is still there, as a paragraph and not a heading
    }

    /// <summary>WCAG 2.5.3 label in name: each piece of text shown on a work card's cover button (the "view" hint, the "1 / 3" counter) is part of its accessible name, word for word.</summary>
    [Theory]
    [InlineData("software")]
    [InlineData("data-analytics")]
    [InlineData("education")]
    [InlineData("product-management")]
    public async Task EveryCoverButtonOnTheWorkPage_HasItsVisibleTextInItsAccessibleName(string key)
    {
        var (app, visitor) = await PublishedAsync(key);
        using var _ = app;
        var html = await visitor.GetStringAsync("/projects");

        var covers = Regex.Matches(html, @"(?<tag><button\b[^>]*>)(?<body>.*?)</button>", RegexOptions.Singleline)
            .Where(m => m.Groups["tag"].Value.Contains("data-lightbox-item") && !Regex.IsMatch(m.Groups["tag"].Value, @"\shidden\b"))
            .ToList();
        Assert.Contains(covers, c => c.Groups["body"].Value.Contains(" / ")); // a cover with a counter, the case the audit found

        foreach (var cover in covers)
        {
            var tag = cover.Groups["tag"].Value;
            var name = Words(Attr(tag, "aria-label") ?? "");
            foreach (var piece in Regex.Split(cover.Groups["body"].Value, "<[^>]+>").Select(Words).Where(w => w.Count > 0))
                Assert.True(ContainsInOrder(name, piece), $"{key} /projects: the name \"{Attr(tag, "aria-label")}\" does not contain the visible text \"{string.Join(' ', piece)}\": {tag}");
        }
    }
}
