namespace Api.Controllers.Models;

/// <summary>An event type. Tags is null in backups made before tags existed.</summary>
public record EventTypeRecord(
    Guid EventTypeId,
    string UserId,
    string Name,
    bool HasQuantity,
    string? QuantityLabel,
    decimal? DefaultQuantity,
    bool HasText,
    string? TextLabel,
    int SortOrder,
    bool Archived,
    IReadOnlyList<string>? Tags = null)
{
    public static EventTypeRecord From(EventTypeEntity e) =>
        new(e.EventTypeId, e.UserId, e.Name, e.HasQuantity, e.QuantityLabel, e.DefaultQuantity, e.HasText, e.TextLabel, e.SortOrder, e.Archived, e.Tags.ToList());
}
