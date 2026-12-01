using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Services;

// Every foreign key taken from a request must point at something the caller may use.
// Regression for the foreign-reference hole (attaching own rows to another user's account/category).
public sealed class OwnershipGuardTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly ApplicationUser _alice;
    private readonly ApplicationUser _bob;
    private readonly ApplicationUser _admin;

    private readonly Account _aliceAccount;
    private readonly Account _bobAccount;
    private readonly Category _aliceCategory;
    private readonly Category _bobCategory;
    private readonly Category _adminCategory;
    private readonly Debt _aliceDebt;
    private readonly Debt _bobDebt;
    private readonly Lender _aliceLender;
    private readonly Lender _bobLender;
    private readonly Transaction _aliceTransaction;
    private readonly Transaction _bobTransaction;

    public OwnershipGuardTests()
    {
        _alice = _db.AddUser("alice");
        _bob = _db.AddUser("bob");
        _admin = _db.AddUser("root", role: "Administrator");

        _aliceAccount = _db.Add(new Account { UserId = _alice.Id, Name = "Alice Giro" });
        _bobAccount = _db.Add(new Account { UserId = _bob.Id, Name = "Bob Giro" });
        _aliceCategory = _db.Add(new Category { UserId = _alice.Id, Name = "Alice Food" });
        _bobCategory = _db.Add(new Category { UserId = _bob.Id, Name = "Bob Food" });
        _adminCategory = _db.Add(new Category { UserId = _admin.Id, Name = "Shared Food" });
        _aliceLender = _db.Add(new Lender { UserId = _alice.Id, Name = "Alice Bank" });
        _bobLender = _db.Add(new Lender { UserId = _bob.Id, Name = "Bob Bank" });
        _aliceDebt = _db.Add(new Debt { UserId = _alice.Id, Name = "Alice Kredit" });
        _bobDebt = _db.Add(new Debt { UserId = _bob.Id, Name = "Bob Kredit" });
        _aliceTransaction = _db.Add(new Transaction { UserId = _alice.Id, Description = "a", AccountId = _aliceAccount.Id });
        _bobTransaction = _db.Add(new Transaction { UserId = _bob.Id, Description = "b", AccountId = _bobAccount.Id });
    }

    public void Dispose() => _db.Dispose();

    private async Task<AppError?> Check(int userId, int? account = null, int? category = null, int? debt = null, int? lender = null, int? transaction = null)
    {
        await using var db = _db.Create();
        return await OwnershipGuard.CheckAsync(db, userId, account, category, debt, lender, transaction);
    }

    [Fact]
    public async Task Own_rows_are_accepted()
    {
        Assert.Null(await Check(_alice.Id, _aliceAccount.Id, _aliceCategory.Id, _aliceDebt.Id, _aliceLender.Id, _aliceTransaction.Id));
    }

    [Fact]
    public async Task No_references_at_all_is_fine()
    {
        Assert.Null(await Check(_alice.Id));
    }

    [Fact]
    public async Task Another_users_account_is_refused()
    {
        var error = await Check(_alice.Id, account: _bobAccount.Id);
        Assert.NotNull(error);
        Assert.Equal(ErrorCodes.ForeignReference, error.Code);
        Assert.Contains($"Konto {_bobAccount.Id}", error.Message.ToString());
        Assert.Equal(400, error.Status);
    }

    [Fact]
    public async Task Another_users_debt_lender_and_transaction_are_refused()
    {
        Assert.Equal(ErrorCodes.ForeignReference, (await Check(_alice.Id, debt: _bobDebt.Id))!.Code);
        Assert.Equal(ErrorCodes.ForeignReference, (await Check(_alice.Id, lender: _bobLender.Id))!.Code);
        Assert.Equal(ErrorCodes.ForeignReference, (await Check(_alice.Id, transaction: _bobTransaction.Id))!.Code);
    }

    [Fact]
    public async Task A_row_that_does_not_exist_is_refused_with_the_same_error_as_a_foreign_one()
    {
        // Same answer for "belongs to someone else" and "does not exist": no probing of other users' ids.
        var foreign = await Check(_alice.Id, account: _bobAccount.Id);
        var missing = await Check(_alice.Id, account: 99999);

        Assert.NotNull(missing);
        Assert.Equal(foreign!.Code, missing.Code);
        Assert.Equal(foreign.Status, missing.Status);
    }

    [Fact]
    public async Task The_message_never_reveals_who_owns_the_foreign_row()
    {
        var error = await Check(_alice.Id, account: _bobAccount.Id);
        Assert.DoesNotContain("bob", error!.Message.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Bob Giro", error.Message.ToString());
    }

    [Fact]
    public async Task Own_categories_and_the_administrators_shared_categories_are_usable()
    {
        await using var db = _db.Create();
        Assert.True(await OwnershipGuard.CanUseCategoryAsync(db, _alice.Id, _aliceCategory.Id));
        Assert.True(await OwnershipGuard.CanUseCategoryAsync(db, _alice.Id, _adminCategory.Id));
    }

    [Fact]
    public async Task Another_regular_users_category_is_refused()
    {
        await using var db = _db.Create();
        Assert.False(await OwnershipGuard.CanUseCategoryAsync(db, _alice.Id, _bobCategory.Id));
        Assert.False(await OwnershipGuard.CanUseCategoryAsync(db, _alice.Id, 424242));

        var error = await Check(_alice.Id, category: _bobCategory.Id);
        Assert.Equal(ErrorCodes.ForeignReference, error!.Code);
        Assert.Contains($"Kategorie {_bobCategory.Id}", error.Message.ToString());
    }

    [Fact]
    public async Task An_administrator_cannot_use_a_regular_users_category_either()
    {
        await using var db = _db.Create();
        Assert.False(await OwnershipGuard.CanUseCategoryAsync(db, _admin.Id, _aliceCategory.Id));
    }

    [Fact]
    public async Task The_first_violation_is_returned_in_a_fixed_order()
    {
        // Account is checked before category, category before debt.
        var error = await Check(_alice.Id, account: _bobAccount.Id, category: _bobCategory.Id, debt: _bobDebt.Id);
        Assert.Contains("Konto", error!.Message.ToString());

        error = await Check(_alice.Id, account: _aliceAccount.Id, category: _bobCategory.Id, debt: _bobDebt.Id);
        Assert.Contains("Kategorie", error!.Message.ToString());
    }

    [Fact]
    public async Task The_individual_checks_agree_with_the_combined_check()
    {
        await using var db = _db.Create();
        Assert.True(await OwnershipGuard.OwnsAccountAsync(db, _alice.Id, _aliceAccount.Id));
        Assert.False(await OwnershipGuard.OwnsAccountAsync(db, _alice.Id, _bobAccount.Id));
        Assert.True(await OwnershipGuard.OwnsDebtAsync(db, _alice.Id, _aliceDebt.Id));
        Assert.False(await OwnershipGuard.OwnsDebtAsync(db, _alice.Id, _bobDebt.Id));
        Assert.True(await OwnershipGuard.OwnsLenderAsync(db, _alice.Id, _aliceLender.Id));
        Assert.False(await OwnershipGuard.OwnsLenderAsync(db, _alice.Id, _bobLender.Id));
        Assert.True(await OwnershipGuard.OwnsTransactionAsync(db, _alice.Id, _aliceTransaction.Id));
        Assert.False(await OwnershipGuard.OwnsTransactionAsync(db, _alice.Id, _bobTransaction.Id));
    }

    [Fact]
    public void NotOwned_uses_the_contract_code_and_a_German_text()
    {
        var error = OwnershipGuard.NotOwned(Messages.Finance.ForeignAccount.With(5));
        Assert.Equal("reference.not_owned", error.Code);
        Assert.Contains("Konto 5", error.Message.ToString());
        Assert.Contains("gehört nicht zu deinem Konto", error.Message.ToString());
    }
}
