using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models;

/// <summary>
/// Logs an event: either of one of the user's event types (EventTypeId, plus a Quantity if the
/// type has one and optionally Text if it has a text input), or a free-text event (Description,
/// no EventTypeId). Either may have Tags (any names; usually ones the type offers). OccurredAt
/// defaults to now.
/// </summary>
public record CreateEventRequest(
    Guid? EventTypeId = null,
    [MaxLength(200)] string? Description = null,
    [Range(0.01, double.MaxValue)] decimal? Quantity = null,
    [MaxLength(200)] string? Text = null,
    [MaxLength(500)] string? Notes = null,
    DateTime? OccurredAt = null,
    IReadOnlyList<string>? Tags = null);
