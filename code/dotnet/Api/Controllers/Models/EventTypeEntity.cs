namespace Api.Controllers.Models;

public class EventTypeEntity
{
    public Guid EventTypeId { get; init; }
    public string UserId { get; init; } = null!;
    public string Name { get; set; } = null!;
    public bool HasQuantity { get; set; }
    public string? QuantityLabel { get; set; }
    public decimal? DefaultQuantity { get; set; }
    public bool HasText { get; set; }
    public string? TextLabel { get; set; }
    public int SortOrder { get; set; }
    public bool Archived { get; set; }
    /// <summary>The tags offered when logging this type, in display order.</summary>
    public List<string> Tags { get; set; } = [];
}
