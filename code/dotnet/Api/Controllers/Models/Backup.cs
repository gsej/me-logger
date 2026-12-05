namespace Api.Controllers.Models;

/// <summary>
/// A full-database snapshot: all users, event types (including archived ones) and events
/// (including soft-deleted ones).
/// </summary>
public record Backup(
    IEnumerable<User>? Users,
    IEnumerable<EventTypeRecord>? EventTypes,
    IEnumerable<EventRecord>? Events);
