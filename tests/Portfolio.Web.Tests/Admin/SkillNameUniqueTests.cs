using System.Net;
using Microsoft.EntityFrameworkCore;
using Portfolio.Data;
using Portfolio.Data.Entities;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Xunit;

namespace Portfolio.Web.Tests.Admin;

/// <summary>
/// The unique index on the normalised skill name (<c>Skills.NameKey</c>, a stored computed column), and what the skill editor and the importer do when
/// it refuses a row. These run on SQLite, which has the same index and the same expression; the SQL Server migration is not run here.
/// </summary>
public class SkillNameUniqueTests
{
    private const string Edit = ContentFlow.Skills + "/edit";

    private static Skill Row(string name, string group = "Backend", int order = 1) =>
        new() { Name = name, Group = group, SortOrder = order, ConcurrencyStamp = ContentEditor.NewStamp() };

    // ---------------------------------------------------------------- the index itself

    [Theory]
    [InlineData("C#", "C#")]
    [InlineData("C#", "c#")]
    [InlineData("Docker", "DOCKER")]
    [InlineData("Docker", "  Docker")]
    [InlineData("Docker", "Docker   ")]
    [InlineData("SQL Server", " sql server ")]
    public async Task TheDatabaseRefusesASecondSkillWithTheSameNormalisedName(string first, string second)
    {
        using var database = new TestDatabase();
        using (var db = database.CreateContext()) { db.Skills.Add(Row(first)); await db.SaveChangesAsync(); }

        using var again = database.CreateContext();
        again.Skills.Add(Row(second, "Cloud/DevOps", 2));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync());

        Assert.True(SiteProfileProvider.IsDuplicateKey(ex)); // the one check the editors and the importer use
        using var check = database.CreateContext();
        Assert.Single(await check.Skills.ToListAsync());
    }

    [Fact]
    public async Task DifferentNames_ARenameToATakenName_AndAFreedName_BehaveAsExpected()
    {
        using var database = new TestDatabase();
        using (var db = database.CreateContext())
        {
            db.Skills.AddRange(Row("Go"), Row("Gopher", order: 2), Row("Rust", order: 3)); // a prefix is not a duplicate
            await db.SaveChangesAsync();
        }

        using (var db = database.CreateContext()) // renaming onto an existing name is refused
        {
            (await db.Skills.SingleAsync(s => s.Name == "Rust")).Name = "GO";
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.True(SiteProfileProvider.IsDuplicateKey(ex));
        }

        using (var db = database.CreateContext()) // the key follows a rename, so the old name is free again
        {
            (await db.Skills.SingleAsync(s => s.Name == "Go")).Name = "Golang";
            db.Skills.Add(Row("go", order: 4));
            await db.SaveChangesAsync();
            Assert.Equal(4, await db.Skills.CountAsync());
        }
    }

    [Fact]
    public async Task DeletingASkill_FreesItsName()
    {
        using var database = new TestDatabase();
        using (var db = database.CreateContext()) { db.Skills.Add(Row("Kafka")); await db.SaveChangesAsync(); }
        using (var db = database.CreateContext()) { db.Skills.Remove(await db.Skills.SingleAsync()); await db.SaveChangesAsync(); }

        using var again = database.CreateContext();
        again.Skills.Add(Row("kafka"));
        await again.SaveChangesAsync();
    }

    [Fact]
    public void TheModel_HasTheUniqueIndex_OnAShadowColumnComputedFromName()
    {
        using var database = new TestDatabase(createSchema: false);
        using var db = database.CreateContext();
        var skill = db.Model.FindEntityType(typeof(Skill))!;

        var index = Assert.Single(skill.GetIndexes(), i => i.Properties.Any(p => p.Name == PortfolioDbContext.SkillNameKey));
        Assert.True(index.IsUnique);
        Assert.Null(index.GetFilter());
        var key = skill.FindProperty(PortfolioDbContext.SkillNameKey)!;
        Assert.True(key.IsShadowProperty());
        Assert.Equal("LOWER(LTRIM(RTRIM([Name])))", key.GetComputedColumnSql());
    }

    // ---------------------------------------------------------------- the skill editor

    [Fact]
    public async Task TheEditor_ATakenNameLandingBetweenTheCheckAndTheSave_GetsTheNameExistsMessage_NotAServerError()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);

        // The name check has passed when this runs; a row with the same name then lands, without touching the list stamp (as a concurrent create can).
        var response = await app.OverlapAsync(
            () => ContentFlow.PostAsync(owner, Edit, ContentFlow.Fields(("Name", "Raced skill"), ("Group", "Backend"))),
            async () =>
            {
                using var db = app.CreateDbContext();
                db.Skills.Add(Row("raced SKILL", "Cloud/DevOps"));
                await db.SaveChangesAsync();
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode); // the form again, not a 500
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("You already have a skill called \"Raced skill\". Edit that one instead.", page);
        Assert.Contains("value=\"Raced skill\"", page); // what was typed is kept
        using var check = app.CreateDbContext();
        Assert.Equal("raced SKILL", (await check.Skills.SingleAsync()).Name);
    }

    [Fact]
    public async Task TheEditor_TheOrdinaryDuplicateCheck_StillGivesTheSameMessage()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        await ContentFlow.PostAsync(owner, Edit, ContentFlow.Fields(("Name", "Terraform"), ("Group", "Cloud/DevOps")));

        var response = await ContentFlow.PostAsync(owner, Edit, ContentFlow.Fields(("Name", " terraform "), ("Group", "Backend")));

        Assert.Contains("You already have a skill called \"terraform\". Edit that one instead.", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Single(await new TestRows(app).SkillsAsync());
    }

    // ---------------------------------------------------------------- the importer

    [Fact]
    public async Task TheImporter_ANameTakenAfterTheLastCheck_IsRefusedWithAMessage_AndTheOtherRowsAreStillAdded()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        var token = await TransferFlow.HoldAsync(owner, ImportHarness.Table("skills", new { name = "Raced", group = "From file" }, new { name = "Calm", group = "From file" }));

        // The row is checked against the keys read after the preview; this one lands between that check and the save.
        app.BeforeOrderedSave = async () =>
        {
            using var db = app.CreateDbContext();
            db.Skills.Add(Row("RACED", "Someone else"));
            await db.SaveChangesAsync();
        };
        var response = await TransferFlow.ConfirmAsync(owner, token);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        app.BeforeOrderedSave = null;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("was added with the same name while the import was running, so this one was not added", page);
        Assert.Contains("1 added", page);
        using var check = app.CreateDbContext();
        var names = await check.Skills.OrderBy(s => s.Id).Select(s => s.Name).ToListAsync();
        Assert.Equal(["RACED", "Calm"], names);
    }

    private sealed class TestRows(AdminApp app)
    {
        public async Task<List<Skill>> SkillsAsync()
        {
            using var db = app.CreateDbContext();
            return await db.Skills.AsNoTracking().ToListAsync();
        }
    }
}
