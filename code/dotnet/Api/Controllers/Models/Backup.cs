namespace Api.Controllers.Models;

/// <summary>
/// A full-database snapshot: all users, event types (including archived ones), events
/// (including soft-deleted ones) and "manages" relationships. <paramref name="Manages"/> is null
/// in backups made before relationships existed; a restore then keeps the current ones.
/// </summary>
public record Backup(
    IEnumerable<User>? Users,
    IEnumerable<EventTypeRecord>? EventTypes,
    IEnumerable<EventRecord>? Events,
    IEnumerable<ManagesRecord>? Manages = null);
