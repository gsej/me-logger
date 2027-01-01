using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models;

/// <summary>A new event type; it goes to the end of the user's list. Tags are in display order.</summary>
public record CreateEventTypeRequest(
    [Required, MaxLength(100)] string Name,
    bool HasQuantity = false,
    [MaxLength(50)] string? QuantityLabel = null,
    [Range(0.01, double.MaxValue)] decimal? DefaultQuantity = null,
    bool HasText = false,
    [MaxLength(50)] string? TextLabel = null,
    IReadOnlyList<string>? Tags = null);
