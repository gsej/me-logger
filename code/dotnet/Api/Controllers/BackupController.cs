using Api.Controllers.Models;
using Api.DataAccess;
using Api.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/backup")]
[ServiceFilter(typeof(ApiKeyAuthFilter))]
// A backup is every user's data and a restore replaces it, so both are admin-only.
[ServiceFilter(typeof(AdminFilter))]
public class BackupController : ControllerBase
{
    private readonly UserRepository _userRepository;
    private readonly EventTypeRepository _eventTypeRepository;
    private readonly EventRepository _eventRepository;

    public BackupController(
        UserRepository userRepository,
        EventTypeRepository eventTypeRepository,
        EventRepository eventRepository)
    {
        _userRepository = userRepository;
        _eventTypeRepository = eventTypeRepository;
        _eventRepository = eventRepository;
    }

    [HttpGet]
    public async Task<Backup> GetBackup()
    {
        var users = (await _userRepository.GetAllAsync()).Select(entity => new User(entity.UserId, entity.IsAdmin, entity.OidcSubject));
        var eventTypes = (await _eventTypeRepository.GetAllAsync()).Select(EventTypeRecord.From);
        var events = (await _eventRepository.GetAllAsync()).Select(EventRecord.From);
        var manages = await _userRepository.GetManagesAsync();
        return new Backup(users, eventTypes, events, manages);
    }

    /// <summary>Replaces the whole database with the snapshot.</summary>
    [HttpPost("restore")]
    public async Task<IActionResult> Restore([FromBody] Backup? backup)
    {
        if (backup?.Users == null || backup.EventTypes == null || backup.Events == null)
            return BadRequest("No records provided");

        // Check every event's type is in the backup before wiping anything.
        var typeIds = backup.EventTypes.Select(t => t.EventTypeId).ToHashSet();
        var missing = backup.Events
            .Where(e => e.EventTypeId is { } id && !typeIds.Contains(id))
            .Select(e => e.EventTypeId!.Value)
            .Distinct()
            .ToList();
        if (missing.Count > 0)
            return BadRequest($"Events refer to event type(s) not in the backup: {string.Join(", ", missing)}.");

        // Backups from before admins existed have no isAdmin; those users keep their current flag.
        var currentUsers = (await _userRepository.GetAllAsync()).ToDictionary(entity => entity.UserId);
        // The same goes for the link to their Keycloak user, unless the backup gives that to someone else.
        var backupSubjects = backup.Users.Select(user => user.oidcSubject).ToHashSet();
        // Likewise, a backup from before "manages" existed keeps the current relationships.
        var manages = backup.Manages ?? await _userRepository.GetManagesAsync();

        // Events refer to event types, so they are deleted first and inserted last.
        await _eventRepository.HardDeleteAllAsync();
        await _eventTypeRepository.HardDeleteAllAsync();
        await _userRepository.DeleteAllManagesAsync();
        foreach (var entity in await _userRepository.GetAllAsync())
        {
            await _userRepository.HardDeleteAsync(entity);
        }

        foreach (var user in backup.Users)
        {
            var current = currentUsers.GetValueOrDefault(user.UserId);
            var isAdmin = user.isAdmin ?? current?.IsAdmin ?? false;
            var subject = user.oidcSubject
                          ?? (backupSubjects.Contains(current?.OidcSubject) ? null : current?.OidcSubject);
            await _userRepository.AddAsync(new UserEntity(user.UserId, isAdmin, subject));
        }
        // Only relationships between users in the restored set; a self-relationship is meaningless.
        var restoredUserIds = backup.Users.Select(user => user.UserId).ToHashSet();
        foreach (var pair in manages.Where(pair =>
                     pair.ManagerUserId != pair.ManagedUserId
                     && restoredUserIds.Contains(pair.ManagerUserId)
                     && restoredUserIds.Contains(pair.ManagedUserId)))
        {
            await _userRepository.AddManagesAsync(pair.ManagerUserId, pair.ManagedUserId);
        }
        foreach (var t in backup.EventTypes)
        {
            await _eventTypeRepository.AddAsync(new EventTypeEntity
            {
                EventTypeId = t.EventTypeId,
                UserId = t.UserId,
                Name = t.Name,
                HasQuantity = t.HasQuantity,
                QuantityLabel = t.QuantityLabel,
                DefaultQuantity = t.DefaultQuantity,
                HasText = t.HasText,
                TextLabel = t.TextLabel,
                SortOrder = t.SortOrder,
                Archived = t.Archived,
                Tags = Tags.Tidy(t.Tags),
            });
        }
        foreach (var e in backup.Events)
        {
            await _eventRepository.AddAsync(new EventEntity
            {
                EventId = e.EventId == Guid.Empty ? Guid.NewGuid() : e.EventId,
                UserId = e.UserId,
                OccurredAt = e.OccurredAt,
                EventTypeId = e.EventTypeId,
                Description = e.Description,
                Quantity = e.Quantity,
                Text = e.Text,
                Notes = e.Notes,
                Deleted = e.Deleted,
                Tags = Tags.Tidy(e.Tags),
            });
        }

        return Ok();
    }
}
