namespace Api.Controllers.Models;

public record EventTypeRecord(
    Guid EventTypeId,
    string UserId,
    string Name,
    bool HasQuantity,
    string? QuantityLabel,
    int? DefaultQuantity,
    bool HasText,
    string? TextLabel,
    int SortOrder,
    bool Archived)
{
    public static EventTypeRecord From(EventTypeEntity e) =>
        new(e.EventTypeId, e.UserId, e.Name, e.HasQuantity, e.QuantityLabel, e.DefaultQuantity, e.HasText, e.TextLabel, e.SortOrder, e.Archived);
}
