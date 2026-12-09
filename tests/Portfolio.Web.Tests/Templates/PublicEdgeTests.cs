using System.Net;
using System.Text.RegularExpressions;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>Shared public-page edges: the not-found page for unknown addresses, the skip link's target and the About empty state.</summary>
public class PublicEdgeTests
{
    [Theory]
    [InlineData("/nope")]
    [InlineData("/talks/x")]
    [InlineData("/certifications/x")]
    [InlineData("/no-such-page")]
    [InlineData("/projects-typo/x")]
    public async Task AnUnknownPublicAddress_ShowsTheBrandedNotFoundPage_WithA404(string path)
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);

        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Head })
        {
            var response = await app.NewClient().SendAsync(new HttpRequestMessage(method, path));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            if (method == HttpMethod.Head) continue;
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains("Page not found", html, StringComparison.Ordinal);
            Assert.Contains("<meta name=\"robots\" content=\"noindex,nofollow\" />", html);
            Assert.DoesNotContain("rel=\"canonical\"", html);
        }
    }

    [Fact]
    public async Task AHiddenSection_StillShowsTheBrandedNotFoundPage()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app, "healthcare"); // blog and talks are off in this template
        foreach (var path in new[] { "/blog", "/talks" })
        {
            var response = await app.NewClient().GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Contains("Page not found", await response.Content.ReadAsStringAsync());
        }
        _ = owner;
    }

    [Fact]
    public async Task OnlyPageAddressesGetThePage_NotFilesPostsOrUploads()
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);
        var client = app.NewClient();

        foreach (var path in new[] { "/img/missing.png", "/uploads/missing", "/css/missing.css" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }
        var post = await client.PostAsync("/nope", new StringContent(""));
        Assert.NotEqual(HttpStatusCode.OK, post.StatusCode);
        Assert.DoesNotContain("Page not found", await post.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/about")]
    [InlineData("/nope")]
    public async Task EveryPublicPage_HasAFocusableMain_ThatTheSkipLinkPointsAt(string path)
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);
        var html = await (await app.NewClient().GetAsync(path)).Content.ReadAsStringAsync();

        Assert.Contains("<a href=\"#main-content\"", html);
        Assert.Matches(@"<main\b(?=[^>]*\sid=""main-content"")(?=[^>]*\stabindex=""-1"")[^>]*>", html);
        Assert.Single(Regex.Matches(html, @"\sid=""main-content"""));
    }

    [Theory]
    [InlineData("software")]
    [InlineData("healthcare")]
    [InlineData("education")]
    public async Task AnAboutPageWithNoText_HasAHeadingAndAnEmptyState_NotAnEmptyH1(string key)
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app, key); // the wizard's summary becomes a paragraph, so clear the About text
        Assert.Equal(ProfileFlow.About, WizardFlow.Where(await ProfileFlow.PostAsync(owner, ProfileFlow.About, ProfileFlow.AboutFields("Hello", "", "", ""))));
        var html = await app.NewClient().GetStringAsync("/about");
        var empty = new TemplateCatalog(TemplatesDir).Get(key).Copy.About.Empty;

        var headings = Regex.Matches(html, @"<h1\b[^>]*>(?<text>.*?)</h1>", RegexOptions.Singleline);
        Assert.Single(headings);
        Assert.NotEmpty(Regex.Replace(headings[0].Groups["text"].Value, "<[^>]+>", "").Trim());
        Assert.False(string.IsNullOrWhiteSpace(empty));
        Assert.Contains("data-about-empty", html);
        Assert.Contains(WebUtility.HtmlEncode(empty), html);
    }

    [Fact]
    public async Task AnAboutPageWithText_ShowsNoEmptyState()
    {
        using var app = new AdminApp();
        await DemoSite.SeedAsync(app);
        Assert.DoesNotContain("data-about-empty", await app.NewClient().GetStringAsync("/about"));
    }

    private static string TemplatesDir => Path.Combine(AppContext.BaseDirectory, "Templates");
}
