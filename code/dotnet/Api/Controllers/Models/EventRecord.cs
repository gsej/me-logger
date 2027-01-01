namespace Api.Controllers.Models;

/// <summary>A logged event. Tags is null in backups made before tags existed.</summary>
public record EventRecord(
    Guid EventId,
    string UserId,
    DateTime OccurredAt,
    Guid? EventTypeId,
    string Description,
    decimal? Quantity,
    string? Text,
    string? Notes,
    bool Deleted,
    IReadOnlyList<string>? Tags = null)
{
    public static EventRecord From(EventEntity e) =>
        new(e.EventId, e.UserId, e.OccurredAt, e.EventTypeId, e.Description, e.Quantity, e.Text, e.Notes, e.Deleted, e.Tags.ToList());
}
