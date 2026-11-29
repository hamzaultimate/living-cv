using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>What visitors get on /og.png: the saved template's look, never a preview, and fresh after a change.</summary>
public class OgImageRouteTests
{
    [Fact]
    public async Task TheServedImage_DiffersByArchetype_ForTheSameOwner()
    {
        var served = new Dictionary<string, byte[]>();
        foreach (var key in new[] { "software", "healthcare", "design-ux", "sales-bd" }) // showcase, credentials, gallery, results
        {
            using var app = new AdminApp();
            await ContentFlow.BlankSiteAsync(app, key);
            var response = await app.NewClient().GetAsync("/og.png");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            served[key] = await response.Content.ReadAsByteArrayAsync();
        }

        Assert.Equal(4, served.Values.Select(Convert.ToBase64String).Distinct().Count());
    }

    [Fact]
    public async Task TheServedImage_FollowsASwitchOfTemplate_AtOnce()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var before = await visitor.GetByteArrayAsync("/og.png");
        Assert.Equal(before, await visitor.GetByteArrayAsync("/og.png")); // unchanged profile: the second fetch is the cached image

        Assert.Equal(HttpStatusCode.Redirect, (await DemoSite.SwitchTemplateAsync(owner, "healthcare")).StatusCode);

        Assert.NotEqual(before, await visitor.GetByteArrayAsync("/og.png"));
    }

    [Fact]
    public async Task TheServedImage_FollowsTheOwnersAccentPick_OnceTheProfileIsSaved()
    {
        using var app = new AdminApp();
        await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var before = await visitor.GetByteArrayAsync("/og.png");

        using (var db = app.CreateDbContext())
        {
            db.SiteProfiles.Single().AccentColor = "rose";
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();

        Assert.NotEqual(before, await visitor.GetByteArrayAsync("/og.png"));
    }

    [Fact]
    public async Task APreview_NeverChangesTheImage_ForTheOwnerOrForAnyoneElse()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var normal = await visitor.GetByteArrayAsync("/og.png");

        Assert.Equal(normal, await owner.GetByteArrayAsync("/og.png?preview=healthcare"));
        Assert.Equal(normal, await visitor.GetByteArrayAsync("/og.png?preview=healthcare"));
        Assert.Equal(normal, await visitor.GetByteArrayAsync("/og.png"));
    }

    // Fresh apps on purpose: the output cache ignores the query string, so once anyone has fetched
    // /og.png a later "?preview=" is answered from the cache and never reaches the endpoint. Here the
    // preview is the very first request, so the endpoint itself has to ignore it.
    [Fact]
    public async Task APreview_AsTheVeryFirstRequest_StillGivesTheSavedTemplatesImage()
    {
        using var appA = new AdminApp();
        var ownerA = await ContentFlow.BlankSiteAsync(appA);
        var previewed = await ownerA.GetByteArrayAsync("/og.png?preview=healthcare");

        using var appB = new AdminApp();
        await ContentFlow.BlankSiteAsync(appB);
        var plain = await appB.NewClient().GetByteArrayAsync("/og.png");

        Assert.Equal(plain, previewed);

        // Sanity: healthcare really does draw a different image, so honouring the preview would have shown.
        using var appC = new AdminApp();
        await ContentFlow.BlankSiteAsync(appC, "healthcare");
        var healthcare = await appC.NewClient().GetByteArrayAsync("/og.png");

        Assert.NotEqual(plain, healthcare);
    }
}
