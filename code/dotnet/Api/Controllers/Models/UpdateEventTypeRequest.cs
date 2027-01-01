using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models;

/// <summary>
/// Replaces an event type's editable fields. Archived = false restores an archived type. Tags,
/// if given, replaces the type's tags (in display order); if null they are left as they are.
/// </summary>
public record UpdateEventTypeRequest(
    [Required, MaxLength(100)] string Name,
    bool HasQuantity,
    [MaxLength(50)] string? QuantityLabel,
    int SortOrder,
    bool Archived,
    [Range(0.01, double.MaxValue)] decimal? DefaultQuantity = null,
    bool HasText = false,
    [MaxLength(50)] string? TextLabel = null,
    IReadOnlyList<string>? Tags = null);
