// Usage: dotnet run --project tools/a11y-audit -c Release -- <template-key>
// Starts the app with the given template and its sample content (the same content the setup wizard's "Add sample content" publishes),
// prints one JSON line {"url":..., "paths":[...]} on stdout and serves until its standard input closes.
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Portfolio.Data;
using Portfolio.Data.Seeding;
using Portfolio.Web.Services;

internal static class AuditMain
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 1) { Console.Error.WriteLine("Usage: a11y-audit <template-key>"); return 2; }
        var key = args[0];

        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var uploads = Directory.CreateTempSubdirectory("a11y-audit-uploads-").FullName;

        using var factory = new AuditFactory(connection, uploads, key);
        factory.UseKestrel(0);
        factory.StartServer();
        var url = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');

        var catalog = factory.Services.GetRequiredService<ITemplateCatalog>();
        if (!catalog.All.Any(t => t.Key == key)) { Console.Error.WriteLine($"Unknown template '{key}'."); return 2; }

        using (var db = new PortfolioDbContext(new DbContextOptionsBuilder<PortfolioDbContext>().UseSqlite(connection).Options))
        {
            var starter = catalog.GetStarter(key)?.Clone();
            if (starter is null)
                await PortfolioSeeder.SeedAsync(db, Path.Combine(AppContext.BaseDirectory, "Seed"), SeedMode.IfEmpty);
            else
            {
                starter.Profile.TemplateKey = key;
                starter.Profile.Url = url;
                db.SiteProfiles.RemoveRange(db.SiteProfiles);
                var row = SiteProfileMapper.ToEntity(starter.Profile);
                SiteProfileMapper.FitToColumns(row);
                db.SiteProfiles.Add(row);
                db.Experiences.AddRange(starter.Experiences);
                db.Skills.AddRange(starter.Skills);
                db.Projects.AddRange(starter.Projects);
                db.Certifications.AddRange(starter.Certifications);
                db.Testimonials.AddRange(starter.Testimonials);
                await db.SaveChangesAsync();
            }
        }
        factory.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();

        string project, post;
        using (var db = new PortfolioDbContext(new DbContextOptionsBuilder<PortfolioDbContext>().UseSqlite(connection).Options))
        {
            project = db.Projects.OrderBy(p => p.SortOrder).Select(p => p.Slug).FirstOrDefault() ?? "";
            post = db.BlogPosts.Where(b => !b.Draft).OrderByDescending(b => b.Date).Select(b => b.Slug).FirstOrDefault() ?? "";
        }
        var paths = new List<string> { "/", "/about", "/experience", "/projects", "/skills", "/certifications", "/blog", "/talks", "/cv", "/contact", "/privacy" };
        if (project != "") paths.Add("/projects/" + project);
        if (post != "") paths.Add("/blog/" + post);

        Console.Out.WriteLine(JsonSerializer.Serialize(new { url, paths }));
        Console.Out.Flush();
        await Console.In.ReadToEndAsync(); // the parent closes stdin (or exits) to stop the server
        return 0;
    }
}

internal sealed class AuditFactory(SqliteConnection connection, string uploads, string templateKey) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        // The factory guesses the content root from the solution layout; name it, so wwwroot and the templates are found wherever this runs from.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Portfolio.slnx"))) root = root.Parent;
        builder.UseStaticWebAssets(); // serves wwwroot (the compiled stylesheet and scripts) outside Development too
        builder.UseContentRoot(Path.Combine(root?.FullName ?? throw new InvalidOperationException("Repository root not found."), "src", "Portfolio.Web"));
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "sqlite-audit",
            ["Uploads:Path"] = uploads,
            ["Site:TemplateKey"] = templateKey,
            // stdout carries only the one JSON line below; the app's logs go to stderr.
            ["Logging:Console:LogToStandardErrorThreshold"] = "Trace",
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll(typeof(DbContextOptions<PortfolioDbContext>));
            services.RemoveAll(typeof(DbContextOptions));
            services.RemoveAll(typeof(PortfolioDbContext));
            foreach (var d in services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericArguments().Contains(typeof(PortfolioDbContext))).ToList())
                services.Remove(d);
            services.AddDbContext<PortfolioDbContext>(o => o.UseSqlite(connection));
            using var db = new PortfolioDbContext(new DbContextOptionsBuilder<PortfolioDbContext>().UseSqlite(connection).Options);
            db.Database.EnsureCreated();
        });
    }
}
