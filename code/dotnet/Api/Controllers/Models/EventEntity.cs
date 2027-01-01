namespace Api.Controllers.Models;

public class EventEntity
{
    public Guid EventId { get; init; }
    public string UserId { get; init; } = null!;
    public DateTime OccurredAt { get; init; }
    public Guid? EventTypeId { get; init; }
    public string Description { get; init; } = null!;
    public decimal? Quantity { get; init; }
    public string? Text { get; init; }
    public string? Notes { get; init; }
    public bool Deleted { get; set; }
    /// <summary>The tags the event was logged with.</summary>
    public List<string> Tags { get; init; } = [];
}
