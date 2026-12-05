namespace Api.Controllers.Models;

public record EventRecord(
    Guid EventId,
    string UserId,
    DateTime OccurredAt,
    Guid? EventTypeId,
    string Description,
    int? Quantity,
    string? Text,
    string? Notes,
    bool Deleted)
{
    public static EventRecord From(EventEntity e) =>
        new(e.EventId, e.UserId, e.OccurredAt, e.EventTypeId, e.Description, e.Quantity, e.Text, e.Notes, e.Deleted);
}
