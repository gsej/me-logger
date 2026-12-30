namespace Api.Controllers.Models;

/// <summary>
/// A user in a backup. <paramref name="isAdmin"/> is null in backups made before admins
/// existed; a restore then keeps the user's current flag. Likewise <paramref name="oidcSubject"/>,
/// the user's Keycloak ID: null keeps the current link.
/// </summary>
public record User(string UserId, bool? isAdmin = null, string? oidcSubject = null);
