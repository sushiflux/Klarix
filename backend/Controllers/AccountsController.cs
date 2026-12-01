using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Dtos;
using Klarix.Api.Services;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Klarix.Api.Localization;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/accounts")]
[Authorize]
public class AccountsController(AccountService svc, ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await svc.GetWithBalancesAsync(UserId));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Account account)
    {
        // Over-posting guard: ids are assigned by the database.
        account.Id     = 0;
        account.UserId = UserId;
        var result = await svc.CreateAsync(account);
        await log.LogAsync(UserId, UserName, LogActions.AccountCreated, LogCategories.Data);
        return Ok(result);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] Account account)
    {
        account.Id     = id;
        account.UserId = UserId;
        var result = await svc.UpdateAsync(account);
        if (result is null) return NotFoundError(Messages.Finance.AccountNotFound);
        await log.LogAsync(UserId, UserName, LogActions.AccountUpdated, LogCategories.Data);
        return Ok(result);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await svc.DeleteAsync(id, UserId);
        if (!ok) return NotFoundError(Messages.Finance.AccountNotFound);
        await log.LogAsync(UserId, UserName, LogActions.AccountDeleted, LogCategories.Data);
        return NoContent();
    }

    [HttpPatch("{id:int}/balance")]
    public async Task<IActionResult> UpdateBalance(int id, [FromBody] UpdateBalanceRequest req)
    {
        var ok = await svc.UpdateCurrentBalanceAsync(id, req.Balance, UserId);
        return ok ? NoContent() : NotFoundError(Messages.Finance.AccountNotFound);
    }
}

public record UpdateBalanceRequest(decimal Balance);
