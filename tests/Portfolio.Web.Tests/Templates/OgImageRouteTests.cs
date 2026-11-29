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
        Assert.Equal(before, await visitor.GetByteArrayAsync("/og.png")); // unchanged profile: the same image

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
}
