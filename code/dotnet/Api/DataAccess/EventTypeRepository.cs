using Api.Controllers.Models;
using Microsoft.Data.Sqlite;

namespace Api.DataAccess;

public class EventTypeRepository
{
    private const string SelectEventTypes =
        "SELECT EventTypeId, UserId, Name, HasQuantity, QuantityLabel, DefaultQuantity, HasText, TextLabel, SortOrder, Archived, Tags " +
        "FROM EventTypes";

    private readonly string _connectionString;

    public EventTypeRepository(string connectionString)
    {
        _connectionString = ConnectionStrings.WithForeignKeys(connectionString);
    }

    /// <summary>A user's event types, in display order; archived ones only if asked for.</summary>
    public async Task<IReadOnlyList<EventTypeEntity>> GetAllAsync(string userId, bool includeArchived)
    {
        var where = includeArchived ? "WHERE UserId = $userId" : "WHERE UserId = $userId AND Archived = 0";
        return await QueryAsync($"{SelectEventTypes} {where} ORDER BY SortOrder, Name",
            c => c.Parameters.AddWithValue("$userId", userId));
    }

    /// <summary>Every event type of every user (for backups).</summary>
    public async Task<IReadOnlyList<EventTypeEntity>> GetAllAsync() =>
        await QueryAsync($"{SelectEventTypes} ORDER BY UserId, SortOrder", _ => { });

    public async Task<EventTypeEntity?> GetByIdAsync(Guid eventTypeId, string userId)
    {
        var results = await QueryAsync($"{SelectEventTypes} WHERE EventTypeId = $id AND UserId = $userId", c =>
        {
            c.Parameters.AddWithValue("$id", eventTypeId.ToString());
            c.Parameters.AddWithValue("$userId", userId);
        });
        return results.SingleOrDefault();
    }

    public async Task AddAsync(EventTypeEntity entity)
    {
        await ExecuteAsync(
            "INSERT INTO EventTypes (EventTypeId, UserId, Name, HasQuantity, QuantityLabel, DefaultQuantity, HasText, TextLabel, SortOrder, Archived, Tags) " +
            "VALUES ($id, $userId, $name, $hasQuantity, $quantityLabel, $defaultQuantity, $hasText, $textLabel, $sortOrder, $archived, $tags)",
            c => AddParameters(c, entity));
    }

    public async Task UpdateAsync(EventTypeEntity entity)
    {
        await ExecuteAsync(
            "UPDATE EventTypes SET Name = $name, HasQuantity = $hasQuantity, QuantityLabel = $quantityLabel, " +
            "DefaultQuantity = $defaultQuantity, HasText = $hasText, TextLabel = $textLabel, SortOrder = $sortOrder, Archived = $archived, Tags = $tags WHERE EventTypeId = $id AND UserId = $userId",
            c => AddParameters(c, entity));
    }

    public async Task HardDeleteAllAsync() => await ExecuteAsync("DELETE FROM EventTypes", _ => { });

    private static void AddParameters(SqliteCommand command, EventTypeEntity entity)
    {
        command.Parameters.AddWithValue("$id", entity.EventTypeId.ToString());
        command.Parameters.AddWithValue("$userId", entity.UserId);
        command.Parameters.AddWithValue("$name", entity.Name.Trim());
        command.Parameters.AddWithValue("$hasQuantity", entity.HasQuantity ? 1 : 0);
        command.Parameters.AddWithValue("$quantityLabel", (object?)TextValues.NullIfBlank(entity.QuantityLabel) ?? DBNull.Value);
        command.Parameters.AddWithValue("$defaultQuantity", (object?)entity.DefaultQuantity ?? DBNull.Value);
        command.Parameters.AddWithValue("$hasText", entity.HasText ? 1 : 0);
        command.Parameters.AddWithValue("$textLabel", (object?)TextValues.NullIfBlank(entity.TextLabel) ?? DBNull.Value);
        command.Parameters.AddWithValue("$sortOrder", entity.SortOrder);
        command.Parameters.AddWithValue("$archived", entity.Archived ? 1 : 0);
        command.Parameters.AddWithValue("$tags", Tags.ToJson(entity.Tags));
    }

    private async Task<IReadOnlyList<EventTypeEntity>> QueryAsync(string sql, Action<SqliteCommand> bind)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        bind(command);

        var results = new List<EventTypeEntity>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(new EventTypeEntity
            {
                EventTypeId = Guid.Parse(reader.GetString(0)),
                UserId = reader.GetString(1),
                Name = reader.GetString(2),
                HasQuantity = reader.GetInt32(3) != 0,
                QuantityLabel = reader.IsDBNull(4) ? null : reader.GetString(4),
                DefaultQuantity = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                HasText = reader.GetInt32(6) != 0,
                TextLabel = reader.IsDBNull(7) ? null : reader.GetString(7),
                SortOrder = reader.GetInt32(8),
                Archived = reader.GetInt32(9) != 0,
                Tags = Tags.FromJson(reader.GetString(10)),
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
