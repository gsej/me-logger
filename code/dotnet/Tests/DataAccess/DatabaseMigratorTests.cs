using Api.DataAccess;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;

namespace Tests.DataAccess;

public class DatabaseMigratorTests : IDisposable
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"migrator-tests-{Guid.NewGuid():N}.db");
    private string ConnectionString => $"Data Source={_dbPath};Pooling=False";

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public void Migrate_OnANewDatabase_CreatesTheTablesAndRecordsTheScripts()
    {
        DatabaseMigrator.Migrate(ConnectionString);

        TableNames().Should().Contain(new[] { "Users", "EventTypes", "Events", "Manages", "SchemaVersions" });
        AppliedScripts().Select(Path.GetFileNameWithoutExtension).Should().Equal(
            "Api.Migrations.0001_InitialSchema",
            "Api.Migrations.0002_AddUserIsAdmin",
            "Api.Migrations.0003_AddManages",
            "Api.Migrations.0004_AddTags",
            "Api.Migrations.0005_AddUserOidcSubject");
        Strings("SELECT name FROM pragma_table_info('EventTypes')").Should().Contain("Tags");
        Strings("SELECT name FROM pragma_table_info('Events')").Should().Contain("Tags");
    }

    [Fact]
    public void Migrate_RunTwice_AppliesEachScriptOnce()
    {
        DatabaseMigrator.Migrate(ConnectionString);
        var afterFirst = AppliedScripts();

        DatabaseMigrator.Migrate(ConnectionString);

        AppliedScripts().Should().Equal(afterFirst);
    }

    [Fact]
    public void Migrate_0002_LeavesExistingUsersAsNonAdmins()
    {
        // Bring a database to the schema before 0002: migrate fully, then drop IsAdmin and
        // forget 0002, so the next migration runs it again over this user.
        DatabaseMigrator.Migrate(ConnectionString);
        Execute(ConnectionString, """
            ALTER TABLE Users DROP COLUMN IsAdmin;
            DELETE FROM SchemaVersions WHERE ScriptName LIKE '%0002_AddUserIsAdmin%';
            INSERT INTO Users (UserId) VALUES ('alice');
            """);

        DatabaseMigrator.Migrate(ConnectionString);

        Strings("SELECT UserId || ':' || IsAdmin FROM Users").Should().Equal("alice:0");
    }

    [Fact]
    public void Events_CannotReferToAnEventTypeThatDoesNotExist()
    {
        DatabaseMigrator.Migrate(ConnectionString);

        var act = () => Execute(ConnectionStrings.WithForeignKeys(ConnectionString), """
            INSERT INTO Events (EventId, UserId, OccurredAt, EventTypeId, Description)
            VALUES ('e1', 'alice', '2026-01-01T00:00:00Z', 'no-such-type', 'x')
            """);

        act.Should().Throw<SqliteException>();
    }

    private List<string> TableNames() =>
        Strings("SELECT name FROM sqlite_master WHERE type = 'table'");

    private List<string> AppliedScripts() =>
        Strings("SELECT ScriptName FROM SchemaVersions ORDER BY ScriptName");

    private List<string> Strings(string sql)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        var results = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) results.Add(reader.GetString(0));
        return results;
    }

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
