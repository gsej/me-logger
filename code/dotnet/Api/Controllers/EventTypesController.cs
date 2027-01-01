using Api.Controllers.Models;
using Api.DataAccess;
using Api.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

/// <summary>
/// The current user's event types: the events offered on the Log page. Deleting one archives
/// it, so events already logged against it keep their reference; it can be restored later.
/// A type's tags are just the names offered as chips when logging it.
/// </summary>
[ApiController]
[Route("api/event-types")]
[ServiceFilter(typeof(ApiKeyAuthFilter))]
public class EventTypesController : ControllerBase
{
    private readonly EventTypeRepository _eventTypeRepository;

    public EventTypesController(EventTypeRepository eventTypeRepository)
    {
        _eventTypeRepository = eventTypeRepository;
    }

    private string UserId => (string)HttpContext.Items[ApiKeyAuthFilter.UserIdKeyname]!;

    [HttpGet]
    public async Task<IEnumerable<EventTypeRecord>> GetAll([FromQuery] bool includeArchived = false) =>
        (await _eventTypeRepository.GetAllAsync(UserId, includeArchived)).Select(EventTypeRecord.From);

    [HttpGet("{eventTypeId:guid}")]
    public async Task<IActionResult> Get(Guid eventTypeId)
    {
        var entity = await _eventTypeRepository.GetByIdAsync(eventTypeId, UserId);
        return entity == null ? NotFound() : Ok(EventTypeRecord.From(entity));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateEventTypeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Name is required.");
        if (Tags.Check(request.Tags) is { } tagError)
            return BadRequest(tagError);
        if (request.DefaultQuantity is { } quantity && decimal.Round(quantity, 2) != quantity)
            return BadRequest("A default quantity can have at most 2 decimal places.");

        var existing = await _eventTypeRepository.GetAllAsync(UserId, includeArchived: true);
        if (await NameInUseAsync(request.Name, null))
            return Conflict($"There is already an event type called '{request.Name.Trim()}'.");

        var entity = new EventTypeEntity
        {
            EventTypeId = Guid.NewGuid(),
            UserId = UserId,
            Name = request.Name,
            HasQuantity = request.HasQuantity,
            QuantityLabel = request.HasQuantity ? request.QuantityLabel : null,
            DefaultQuantity = request.HasQuantity ? request.DefaultQuantity : null,
            HasText = request.HasText,
            TextLabel = request.HasText ? request.TextLabel : null,
            SortOrder = existing.Count == 0 ? 0 : existing.Max(t => t.SortOrder) + 1,
            Tags = Tags.Tidy(request.Tags),
        };
        await _eventTypeRepository.AddAsync(entity);

        var created = await _eventTypeRepository.GetByIdAsync(entity.EventTypeId, UserId);
        return CreatedAtAction(nameof(Get), new { eventTypeId = entity.EventTypeId }, EventTypeRecord.From(created!));
    }

    [HttpPut("{eventTypeId:guid}")]
    public async Task<IActionResult> Update(Guid eventTypeId, [FromBody] UpdateEventTypeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Name is required.");
        if (Tags.Check(request.Tags) is { } tagError)
            return BadRequest(tagError);
        if (request.DefaultQuantity is { } quantity && decimal.Round(quantity, 2) != quantity)
            return BadRequest("A default quantity can have at most 2 decimal places.");

        var entity = await _eventTypeRepository.GetByIdAsync(eventTypeId, UserId);
        if (entity == null)
            return NotFound();

        if (!request.Archived && await NameInUseAsync(request.Name, eventTypeId))
            return Conflict($"There is already an event type called '{request.Name.Trim()}'.");

        entity.Name = request.Name;
        entity.HasQuantity = request.HasQuantity;
        entity.QuantityLabel = request.HasQuantity ? request.QuantityLabel : null;
        entity.DefaultQuantity = request.HasQuantity ? request.DefaultQuantity : null;
        entity.HasText = request.HasText;
        entity.TextLabel = request.HasText ? request.TextLabel : null;
        entity.SortOrder = request.SortOrder;
        entity.Archived = request.Archived;
        if (request.Tags != null)
            entity.Tags = Tags.Tidy(request.Tags);
        await _eventTypeRepository.UpdateAsync(entity);
        return NoContent();
    }

    /// <summary>Archives the event type (it is not deleted).</summary>
    [HttpDelete("{eventTypeId:guid}")]
    public async Task<IActionResult> Archive(Guid eventTypeId)
    {
        var entity = await _eventTypeRepository.GetByIdAsync(eventTypeId, UserId);
        if (entity != null && !entity.Archived)
        {
            entity.Archived = true;
            await _eventTypeRepository.UpdateAsync(entity);
        }
        return NoContent();
    }

    /// <summary>Whether another of the user's active (unarchived) event types has this name.</summary>
    private async Task<bool> NameInUseAsync(string name, Guid? exceptId) =>
        (await _eventTypeRepository.GetAllAsync(UserId, includeArchived: false))
        .Any(t => t.EventTypeId != exceptId && string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
}
