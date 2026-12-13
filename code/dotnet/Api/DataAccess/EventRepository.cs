using System.Globalization;
using Api.Controllers.Models;
using Microsoft.Data.Sqlite;

namespace Api.DataAccess;

public class EventRepository
{
    private const string SelectEvents =
        "SELECT EventId, UserId, OccurredAt, EventTypeId, Description, Quantity, Text, Notes, Deleted, Tags FROM Events";

    private readonly string _connectionString;

    public EventRepository(string connectionString)
    {
        _connectionString = ConnectionStrings.WithForeignKeys(connectionString);
    }

    /// <summary>A user's undeleted events, newest first.</summary>
    public async Task<IReadOnlyList<EventEntity>> GetAllAsync(string userId) =>
        await QueryAsync($"{SelectEvents} WHERE UserId = $userId AND Deleted = 0 ORDER BY OccurredAt DESC",
            c => c.Parameters.AddWithValue("$userId", userId));

    /// <summary>Every event of every user, including deleted ones (for backups).</summary>
    public async Task<IReadOnlyList<EventEntity>> GetAllAsync() =>
        await QueryAsync($"{SelectEvents} ORDER BY OccurredAt", _ => { });

    public async Task<EventEntity?> GetByIdAsync(Guid eventId, string userId)
    {
        var results = await QueryAsync($"{SelectEvents} WHERE EventId = $id AND UserId = $userId AND Deleted = 0", c =>
        {
            c.Parameters.AddWithValue("$id", eventId.ToString());
            c.Parameters.AddWithValue("$userId", userId);
        });
        return results.SingleOrDefault();
    }

    public async Task AddAsync(EventEntity entity)
    {
        await ExecuteAsync(
            "INSERT INTO Events (EventId, UserId, OccurredAt, EventTypeId, Description, Quantity, Text, Notes, Deleted, Tags) " +
            "VALUES ($id, $userId, $occurredAt, $eventTypeId, $description, $quantity, $text, $notes, $deleted, $tags)",
            c =>
            {
                c.Parameters.AddWithValue("$id", entity.EventId.ToString());
                c.Parameters.AddWithValue("$userId", entity.UserId);
                c.Parameters.AddWithValue("$occurredAt", ToUtc(entity.OccurredAt).ToString("O"));
                c.Parameters.AddWithValue("$eventTypeId", entity.EventTypeId is { } typeId ? typeId.ToString() : DBNull.Value);
                c.Parameters.AddWithValue("$description", entity.Description.Trim());
                c.Parameters.AddWithValue("$quantity", (object?)entity.Quantity ?? DBNull.Value);
                c.Parameters.AddWithValue("$text", (object?)TextValues.NullIfBlank(entity.Text) ?? DBNull.Value);
                c.Parameters.AddWithValue("$notes", (object?)TextValues.NullIfBlank(entity.Notes) ?? DBNull.Value);
                c.Parameters.AddWithValue("$deleted", entity.Deleted ? 1 : 0);
                c.Parameters.AddWithValue("$tags", Tags.ToJson(entity.Tags));
            });
    }

    /// <summary>Soft-deletes an event: it stays in the database (and backups) but is no longer listed.</summary>
    public async Task SoftDeleteAsync(Guid eventId, string userId)
    {
        await ExecuteAsync("UPDATE Events SET Deleted = 1 WHERE EventId = $id AND UserId = $userId", c =>
        {
            c.Parameters.AddWithValue("$id", eventId.ToString());
            c.Parameters.AddWithValue("$userId", userId);
        });
    }

    public async Task HardDeleteAllAsync() => await ExecuteAsync("DELETE FROM Events", _ => { });

    /// <summary>Stored times are UTC; a time without a kind is taken to be UTC already.</summary>
    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private async Task<IReadOnlyList<EventEntity>> QueryAsync(string sql, Action<SqliteCommand> bind)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        bind(command);

        var results = new List<EventEntity>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(new EventEntity
            {
                EventId = Guid.Parse(reader.GetString(0)),
                UserId = reader.GetString(1),
                OccurredAt = ToUtc(DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)),
                EventTypeId = reader.IsDBNull(3) ? null : Guid.Parse(reader.GetString(3)),
                Description = reader.GetString(4),
                Quantity = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                Text = reader.IsDBNull(6) ? null : reader.GetString(6),
                Notes = reader.IsDBNull(7) ? null : reader.GetString(7),
                Deleted = reader.GetInt32(8) != 0,
                Tags = Tags.FromJson(reader.GetString(9)),
            });
        }
        return results;
    }

    private async Task ExecuteAsync(string sql, Action<SqliteCommand> bind)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        bind(command);
        await command.ExecuteNonQueryAsync();
    }
}
