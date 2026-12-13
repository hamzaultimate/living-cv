using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Portfolio.Data;

namespace Portfolio.Web.Tests.Support;

/// <summary>
/// The one switch for the test database provider. By default every test runs on an in-memory SQLite database. Set
/// <c>TEST_DB=sqlserver</c> and <c>TEST_DB_CONNECTION</c> (a login that may create and drop databases, for example
/// <c>Server=127.0.0.1,1433;User Id=sa;Password=...;TrustServerCertificate=True</c>) and each <see cref="TestDb"/> gets its own
/// uniquely named SQL Server database, built from the real migrations and dropped when it is disposed.
/// </summary>
public static class TestDbProvider
{
    public const string SwitchVariable = "TEST_DB";
    public const string ConnectionVariable = "TEST_DB_CONNECTION";

    public static bool IsSqlServer { get; } = Read();

    public static string Name => IsSqlServer ? "SQL Server" : "SQLite";

    private static bool Read()
    {
        var value = Environment.GetEnvironmentVariable(SwitchVariable);
        if (string.IsNullOrWhiteSpace(value) || value.Equals("sqlite", StringComparison.OrdinalIgnoreCase)) return false;
        if (!value.Equals("sqlserver", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{SwitchVariable} must be 'sqlite' or 'sqlserver', not '{value}'.");
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            throw new InvalidOperationException($"{SwitchVariable}=sqlserver needs {ConnectionVariable} (a server connection string; the database name is chosen per test).");
        return true;
    }

    internal static string ServerConnection => Environment.GetEnvironmentVariable(ConnectionVariable)!;
}

/// <summary>
/// One database for one test (or one test class, when it is held by a fixture): in-memory SQLite or a throwaway SQL Server database.
/// Hands out options for <see cref="PortfolioDbContext"/> that all point at the same data.
/// </summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection? _sqlite;
    private readonly string? _sqlServerConnection;
    private readonly string? _databaseName;

    public TestDb()
    {
        if (TestDbProvider.IsSqlServer)
        {
            _databaseName = "lcv_test_" + Guid.NewGuid().ToString("N");
            var builder = new SqlConnectionStringBuilder(TestDbProvider.ServerConnection) { InitialCatalog = _databaseName, Pooling = true };
            _sqlServerConnection = builder.ConnectionString;
            Execute($"CREATE DATABASE [{_databaseName}]");
        }
        else
        {
            _sqlite = new SqliteConnection("DataSource=:memory:");
            _sqlite.Open();
        }
    }

    public bool IsSqlServer => _sqlServerConnection is not null;

    /// <summary>The open SQLite connection; only for tests that are about SQLite itself. Throws on SQL Server.</summary>
    public SqliteConnection SqliteConnection => _sqlite ?? throw new InvalidOperationException("This test database is SQL Server.");

    /// <summary>Points <paramref name="options"/> at this database, with the same SQL Server options as the app (retrying execution strategy, 20 s command timeout).</summary>
    public DbContextOptionsBuilder Configure(DbContextOptionsBuilder options) =>
        _sqlite is not null
            ? options.UseSqlite(_sqlite)
            : options.UseSqlServer(_sqlServerConnection!, sql =>
            {
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(4), errorNumbersToAdd: null);
                sql.CommandTimeout(20);
            });

    public DbContextOptions<PortfolioDbContext> Options =>
        (DbContextOptions<PortfolioDbContext>)Configure(new DbContextOptionsBuilder<PortfolioDbContext>()).Options;

    public PortfolioDbContext CreateContext() => new(Options);

    /// <summary>Creates the schema: the model on SQLite, the real migrations on SQL Server.</summary>
    public void CreateSchema()
    {
        using var db = CreateContext();
        if (IsSqlServer) db.Database.Migrate();
        else db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        if (_sqlite is not null) { _sqlite.Dispose(); return; }
        SqlConnection.ClearAllPools();
        try { Execute($"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]"); }
        catch (SqlException) { /* a leftover lcv_test_* database is harmless and is gone with the server */ }
    }

    private static void Execute(string sql)
    {
        using var connection = new SqlConnection(new SqlConnectionStringBuilder(TestDbProvider.ServerConnection) { InitialCatalog = "master" }.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        command.ExecuteNonQuery();
    }
}
