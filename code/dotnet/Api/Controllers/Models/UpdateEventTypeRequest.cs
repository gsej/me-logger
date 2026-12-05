using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models;

/// <summary>Replaces an event type's editable fields. Archived = false restores an archived type.</summary>
public record UpdateEventTypeRequest(
    [Required, MaxLength(100)] string Name,
    bool HasQuantity,
    [MaxLength(50)] string? QuantityLabel,
    int SortOrder,
    bool Archived,
    [Range(1, int.MaxValue)] int? DefaultQuantity = null,
    bool HasText = false,
    [MaxLength(50)] string? TextLabel = null);
