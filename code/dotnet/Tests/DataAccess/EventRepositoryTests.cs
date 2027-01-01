using Api.Controllers.Models;
using Api.DataAccess;
using AwesomeAssertions;

namespace Tests.DataAccess;

public class EventRepositoryTests : IDisposable
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"event-repo-tests-{Guid.NewGuid():N}.db");
    private readonly EventRepository _events;
    private readonly EventTypeRepository _eventTypes;

    public EventRepositoryTests()
    {
        DatabaseMigrator.Migrate($"Data Source={_dbPath}");
        _events = new EventRepository($"Data Source={_dbPath}");
        _eventTypes = new EventTypeRepository($"Data Source={_dbPath}");
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public async Task AddThenGet_RoundTripsTheEvent_WithBlankNotesStoredAsNull()
    {
        var type = new EventTypeEntity { EventTypeId = Guid.NewGuid(), UserId = "alice", Name = "Took laxative", HasQuantity = true };
        await _eventTypes.AddAsync(type);
        var occurredAt = new DateTime(2026, 12, 5, 8, 30, 0, DateTimeKind.Utc);
        var entity = new EventEntity
        {
            EventId = Guid.NewGuid(), UserId = "alice", OccurredAt = occurredAt,
            EventTypeId = type.EventTypeId, Description = "Took laxative", Quantity = 2, Notes = "   ",
        };

        await _events.AddAsync(entity);
        var loaded = await _events.GetByIdAsync(entity.EventId, "alice");

        loaded.Should().BeEquivalentTo(entity, o => o.Excluding(e => e.Notes));
        loaded!.OccurredAt.Kind.Should().Be(DateTimeKind.Utc);
        loaded.Notes.Should().BeNull();
    }

    [Fact]
    public async Task AddThenGet_RoundTripsFractionalQuantities_StoredWithoutTrailingZeros()
    {
        var type = new EventTypeEntity
        {
            EventTypeId = Guid.NewGuid(), UserId = "alice", Name = "Ate", HasQuantity = true, DefaultQuantity = 0.50m,
        };
        await _eventTypes.AddAsync(type);
        var entity = new EventEntity
        {
            EventId = Guid.NewGuid(), UserId = "alice", OccurredAt = DateTime.UtcNow,
            EventTypeId = type.EventTypeId, Description = "Ate", Quantity = 2.25m,
        };

        await _events.AddAsync(entity);

        (await _eventTypes.GetByIdAsync(type.EventTypeId, "alice"))!.DefaultQuantity.Should().Be(0.5m);
        (await _events.GetByIdAsync(entity.EventId, "alice"))!.Quantity.Should().Be(2.25m);
        StoredText("SELECT DefaultQuantity FROM EventTypes").Should().Be("0.5");
        StoredText("SELECT Quantity FROM Events").Should().Be("2.25");
    }

    [Fact]
    public async Task GetAll_ReturnsTheUsersUndeletedEvents_NewestFirst()
    {
        var older = await AddFreeText("alice", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var newer = await AddFreeText("alice", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        var deleted = await AddFreeText("alice", new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc));
        await AddFreeText("bob", new DateTime(2026, 1, 4, 0, 0, 0, DateTimeKind.Utc));
        await _events.SoftDeleteAsync(deleted, "alice");

        var events = await _events.GetAllAsync("alice");

        events.Select(e => e.EventId).Should().Equal(newer, older);
        (await _events.GetAllAsync()).Should().HaveCount(4, "backups include deleted events");
    }

    [Fact]
    public async Task SoftDelete_DoesNotTouchAnotherUsersEvent()
    {
        var bobs = await AddFreeText("bob", DateTime.UtcNow);

        await _events.SoftDeleteAsync(bobs, "alice");

        (await _events.GetByIdAsync(bobs, "bob")).Should().NotBeNull();
    }

    private string StoredText(string sql)
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_dbPath}");
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        return (string)command.ExecuteScalar()!;
    }

    private async Task<Guid> AddFreeText(string userId, DateTime occurredAt)
    {
        var id = Guid.NewGuid();
        await _events.AddAsync(new EventEntity
        {
            EventId = id, UserId = userId, OccurredAt = occurredAt, Description = "Something",
        });
        return id;
    }
}
