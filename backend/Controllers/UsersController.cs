using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Dtos;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Klarix.Api.Localization;

namespace Klarix.Api.Controllers;

// User management. The whole controller is admin-only (policy, checked on the server); every
// action that changes another account additionally needs step-up re-authentication, because it
// can hand an account to someone else or remove data.
[ApiController]
[Route("api/users")]
[Authorize(Policy = Policies.AdminOnly)]
public class UsersController(UserService svc, ActivityLogService log, TwoFactorService twoFactor) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    private static IActionResult UserNotFound(int id) => NotFoundError(Messages.Users.NotFound.With(id));

    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await svc.GetAllAsync());

    [HttpGet("lookup")]
    public async Task<IActionResult> GetLookup() => Ok(await svc.GetLookupAsync());

    [HttpPost]
    [RequireStepUp]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest req)
    {
        var (user, error) = await svc.CreateAsync(req);
        if (error is not null) return Fail(error);
        await log.LogAsync(UserId, UserName, LogActions.UserCreated, LogCategories.Admin,
            targetUserId: user!.Id, targetName: user.Username, detail: $"Rolle: {user.Role}");
        return Ok(user);
    }

    [HttpPut("{id:int}")]
    [RequireStepUp]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest req)
    {
        var existing = await svc.GetByIdAsync(id);
        if (existing is null) return UserNotFound(id);
        var countdownChanged = existing.CountdownEnabled != req.CountdownEnabled ||
                               existing.CountdownItemsJson != req.CountdownItemsJson;

        var (user, error) = await svc.UpdateAsync(id, req);
        if (error is not null) return Fail(error);
        if (user is null) return UserNotFound(id);

        // A role change is its own event (and not hidden behind "UserUpdated"), because it
        // changes what the account may do. A countdown-only change keeps its old action name.
        if (existing.Role != user.Role)
            await log.LogAsync(UserId, UserName, LogActions.RoleChanged, LogCategories.Admin,
                targetUserId: id, targetName: user.Username, detail: $"Rolle: {existing.Role} -> {user.Role}");
        else
            await log.LogAsync(UserId, UserName,
                countdownChanged ? LogActions.CountdownUpdated : LogActions.UserUpdated, LogCategories.Admin,
                targetUserId: id, targetName: user.Username);
        return Ok(user);
    }

    [HttpPut("{id:int}/password")]
    [RequireStepUp]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest req)
    {
        var (error, removedCredentials) = await svc.ResetPasswordAsync(id, req.NewPassword);
        if (error is not null) return Fail(error);
        var target = await svc.GetByIdAsync(id);
        await log.LogAsync(UserId, UserName, LogActions.PasswordReset, LogCategories.Admin,
            targetUserId: id, targetName: target?.Username, detail: "Neues Passwort gesetzt, Sitzungen beendet, Passkeys und Sicherheitsschlüssel entfernt");
        await LogRemovedCredentialsAsync(id, target?.Username, removedCredentials);
        return NoContent();
    }

    [HttpPut("{id:int}/2fa/reset")]
    [RequireStepUp]
    public async Task<IActionResult> ResetTwoFactor(int id)
    {
        if (await twoFactor.ResetAsync(id) is not { } removedCredentials) return UserNotFound(id);
        var target = await svc.GetByIdAsync(id);
        await log.LogAsync(UserId, UserName, LogActions.TwoFactorReset, LogCategories.Admin,
            targetUserId: id, targetName: target?.Username, detail: "Authenticator-App, Passkeys und Sicherheitsschlüssel zurückgesetzt, Sitzungen beendet");
        await LogRemovedCredentialsAsync(id, target?.Username, removedCredentials);
        return NoContent();
    }

    private async Task LogRemovedCredentialsAsync(int targetId, string? targetName, int count)
    {
        if (count <= 0) return;
        await log.LogAsync(UserId, UserName, LogActions.PasskeyRemoved, LogCategories.Admin,
            targetUserId: targetId, targetName: targetName,
            detail: count == 1 ? "1 Passkey/Sicherheitsschlüssel entfernt" : $"{count} Passkeys/Sicherheitsschlüssel entfernt");
    }

    [HttpDelete("{id:int}")]
    [RequireStepUp]
    public async Task<IActionResult> Delete(int id)
    {
        var target = await svc.GetByIdAsync(id);
        var (found, error) = await svc.DeleteAsync(id, UserId);
        if (!found) return UserNotFound(id);
        if (error is not null) return Fail(error);
        await log.LogAsync(UserId, UserName, LogActions.UserDeleted, LogCategories.Admin,
            targetUserId: id, targetName: target?.Username, detail: target is null ? null : $"Rolle: {target.Role}");
        return NoContent();
    }
}
