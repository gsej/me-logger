using Api.Controllers.Models;
using Api.DataAccess;
using Api.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

/// <summary>The current user's logged events.</summary>
[ApiController]
[Route("api/events")]
[ServiceFilter(typeof(ApiKeyAuthFilter))]
public class EventsController : ControllerBase
{
    private readonly EventRepository _eventRepository;
    private readonly EventTypeRepository _eventTypeRepository;

    public EventsController(EventRepository eventRepository, EventTypeRepository eventTypeRepository)
    {
        _eventRepository = eventRepository;
        _eventTypeRepository = eventTypeRepository;
    }

    private string UserId => (string)HttpContext.Items[ApiKeyAuthFilter.UserIdKeyname]!;

    /// <summary>The user's events, newest first (deleted ones excluded).</summary>
    [HttpGet]
    public async Task<IEnumerable<EventRecord>> GetAll() =>
        (await _eventRepository.GetAllAsync(UserId)).Select(EventRecord.From);

    [HttpGet("{eventId:guid}")]
    public async Task<IActionResult> Get(Guid eventId)
    {
        var entity = await _eventRepository.GetByIdAsync(eventId, UserId);
        return entity == null ? NotFound() : Ok(EventRecord.From(entity));
    }

    /// <summary>
    /// Logs an event of one of the user's (unarchived) event types, or a free-text event. A type
    /// with a quantity needs a number of at least 0.01, with at most 2 decimal places; anything
    /// else must have no quantity.
    /// Text is optional, and only for a type with a text input. Tags are optional, for either
    /// kind of event, and needn't be ones the type offers.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateEventRequest request)
    {
        if (Tags.Check(request.Tags) is { } tagError)
            return BadRequest(tagError);
        if (request.Quantity is { } quantity && decimal.Round(quantity, 2) != quantity)
            return BadRequest("A quantity can have at most 2 decimal places.");

        string description;
        if (request.EventTypeId is { } eventTypeId)
        {
            var eventType = await _eventTypeRepository.GetByIdAsync(eventTypeId, UserId);
            if (eventType == null || eventType.Archived)
                return BadRequest("Unknown event type.");
            if (eventType.HasQuantity && request.Quantity == null)
                return BadRequest($"'{eventType.Name}' needs a quantity.");
            if (!eventType.HasQuantity && request.Quantity != null)
                return BadRequest($"'{eventType.Name}' has no quantity.");
            if (!eventType.HasText && request.Text != null)
                return BadRequest($"'{eventType.Name}' has no text.");
            description = eventType.Name;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Description))
                return BadRequest("A description is needed for an event without a type.");
            if (request.Quantity != null)
                return BadRequest("An event without a type has no quantity.");
            if (request.Text != null)
                return BadRequest("An event without a type has no text; use the description.");
            description = request.Description;
        }

        var entity = new EventEntity
        {
            EventId = Guid.NewGuid(),
            UserId = UserId,
            OccurredAt = request.OccurredAt ?? DateTime.UtcNow,
            EventTypeId = request.EventTypeId,
            Description = description,
            Quantity = request.Quantity,
            Text = request.Text,
            Notes = request.Notes,
            Tags = Tags.Tidy(request.Tags),
        };
        await _eventRepository.AddAsync(entity);

        var created = await _eventRepository.GetByIdAsync(entity.EventId, UserId);
        return CreatedAtAction(nameof(Get), new { eventId = entity.EventId }, EventRecord.From(created!));
    }

    /// <summary>Removes an event logged in error (a soft delete; it stays in backups).</summary>
    [HttpDelete("{eventId:guid}")]
    public async Task<IActionResult> Delete(Guid eventId)
    {
        await _eventRepository.SoftDeleteAsync(eventId, UserId);
        return NoContent();
    }
}
