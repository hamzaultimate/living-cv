using Microsoft.EntityFrameworkCore;
using Portfolio.Data;

namespace Portfolio.Web.Tests.Support;

/// <summary>
/// A database with the full model created, shared by every context it hands out: in-memory SQLite by default, a throwaway SQL Server
/// database built from the real migrations when <c>TEST_DB=sqlserver</c> (see <see cref="TestDbProvider"/>).
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly TestDb _db = new();

    public TestDatabase(bool createSchema = true)
    {
        if (createSchema) _db.CreateSchema();
    }

    public bool IsSqlServer => _db.IsSqlServer;

    /// <summary>Points <paramref name="options"/> at this database (for tests that add their own interceptors).</summary>
    public DbContextOptionsBuilder Configure(DbContextOptionsBuilder options) => _db.Configure(options);

    public DbContextOptions<PortfolioDbContext> Options => _db.Options;

    public PortfolioDbContext CreateContext() => _db.CreateContext();

    public void Dispose() => _db.Dispose();
}
