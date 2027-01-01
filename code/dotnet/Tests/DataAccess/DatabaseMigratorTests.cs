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
            "Api.Migrations.0005_AddUserOidcSubject",
            "Api.Migrations.0006_FractionalQuantities");
        Strings("SELECT name FROM pragma_table_info('EventTypes')").Should().Contain("Tags");
        Strings("SELECT name FROM pragma_table_info('Events')").Should().Contain("Tags");
    }

    [Fact]
    public void Migrate_0006_RebuildsQuantitiesAsText_KeepingTheExistingRows()
    {
        // Bring a database to the schema before 0006: migrate fully, then put back the old
        // tables (with whole-number quantity columns and rows) and forget 0006, so the next
        // migration runs it again over them.
        DatabaseMigrator.Migrate(ConnectionString);
        Execute(ConnectionString, """
            DROP TABLE Events;
            DROP TABLE EventTypes;
            CREATE TABLE EventTypes (
                EventTypeId TEXT NOT NULL PRIMARY KEY,
                UserId TEXT NOT NULL,
                Name TEXT NOT NULL,
                HasQuantity INTEGER NOT NULL DEFAULT 0,
                QuantityLabel TEXT,
                DefaultQuantity INTEGER,
                HasText INTEGER NOT NULL DEFAULT 0,
                TextLabel TEXT,
                SortOrder INTEGER NOT NULL DEFAULT 0,
                Archived INTEGER NOT NULL DEFAULT 0,
                Tags TEXT NOT NULL DEFAULT '[]'
            );
            CREATE TABLE Events (
                EventId TEXT NOT NULL PRIMARY KEY,
                UserId TEXT NOT NULL,
                OccurredAt TEXT NOT NULL,
                EventTypeId TEXT REFERENCES EventTypes (EventTypeId),
                Description TEXT NOT NULL,
                Quantity INTEGER,
                Text TEXT,
                Notes TEXT,
                Deleted INTEGER NOT NULL DEFAULT 0,
                Tags TEXT NOT NULL DEFAULT '[]'
            );
            INSERT INTO EventTypes VALUES ('t1', 'alice', 'Took laxative', 1, 'pills', 2, 0, NULL, 0, 0, '[]');
            INSERT INTO Events VALUES ('e1', 'alice', '2026-01-01T00:00:00.0000000Z', 't1', 'Took laxative', 3, NULL, NULL, 0, '[]');
            INSERT INTO Events VALUES ('e2', 'alice', '2026-01-02T00:00:00.0000000Z', NULL, 'Headache', NULL, NULL, NULL, 0, '[]');
            DELETE FROM SchemaVersions WHERE ScriptName LIKE '%0006_FractionalQuantities%';
            """);

        DatabaseMigrator.Migrate(ConnectionString);

        Strings("SELECT DefaultQuantity || ':' || typeof(DefaultQuantity) FROM EventTypes").Should().Equal("2:text");
        Strings("SELECT EventId || ':' || Quantity || ':' || typeof(Quantity) FROM Events WHERE Quantity IS NOT NULL")
            .Should().Equal("e1:3:text");
        // The foreign key still holds after the rebuild.
        var act = () => Execute(ConnectionStrings.WithForeignKeys(ConnectionString), """
            INSERT INTO Events (EventId, UserId, OccurredAt, EventTypeId, Description)
            VALUES ('e3', 'alice', '2026-01-03T00:00:00Z', 'no-such-type', 'x')
            """);
        act.Should().Throw<SqliteException>();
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
