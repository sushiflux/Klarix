using libfintx.FinTS;

namespace Klarix.Api.Tests.Services;

// The facts about libfintx that BankSyncService relies on (see the TAN dialog in BankSyncService and the "Decoupled TAN"
// table of the developer notes). A libfintx update that changes one of them must fail here before it reaches a bank.
public class LibfintxContractTests
{
    private static HBCIDialogResult Result(params string[] codes) =>
        new(codes.Select(c => new HBCIBankMessage(c, "Text " + c)), "");

    [Fact]
    public void Code_0030_means_a_TAN_is_expected_and_is_no_decoupled_signal()
    {
        var r = Result("0030");
        Assert.True(r.IsTanRequired);
        Assert.False(r.IsApprovalRequired);
        Assert.True(r.IsSCARequired);
    }

    [Fact]
    public void Code_3955_means_decoupled_approval_in_the_banking_app()
    {
        var r = Result("3955");
        Assert.True(r.IsApprovalRequired);
        Assert.False(r.IsTanRequired);
        Assert.True(r.IsSCARequired);
    }

    [Fact]
    public void Code_3956_means_still_waiting_and_is_no_success()
    {
        var r = Result("3956");
        Assert.True(r.IsWaitingForApproval);
        Assert.False(r.IsSCARequired);
        Assert.True(r.IsAuthenticationPending);
        Assert.False(r.IsSuccess);
        Assert.False(r.HasError);
    }

    [Fact]
    public void Codes_are_classified_by_their_first_digit()
    {
        Assert.True(new HBCIBankMessage("0010", "").IsSuccess);
        Assert.True(new HBCIBankMessage("3956", "").IsWarning);
        Assert.True(new HBCIBankMessage("9210", "").IsError);
        Assert.True(Result("9210", "3956").HasError);   // an error ends the status loop of ProcessSCA at once
    }

    [Fact]
    public void A_finished_approval_is_no_longer_pending()
    {
        var r = Result("0020");
        Assert.False(r.IsAuthenticationPending);
        Assert.True(r.IsSuccess);
    }

    [Fact]
    public void TANDialog_IsDecoupled_is_never_set_by_the_library()
    {
        var dialog = new TANDialog(_ => Task.FromResult(""));
        Assert.False(dialog.IsDecoupled);
        // The only writer in the assembly would be the property itself; it is a plain auto-property.
        var setter = typeof(TANDialog).GetProperty(nameof(TANDialog.IsDecoupled))!.SetMethod!;
        Assert.True(setter.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false));
    }

    [Fact]
    public void ConnectionDetails_and_balances_have_the_types_BankSyncService_uses()
    {
        Assert.Equal(typeof(int), typeof(libfintx.FinTS.Data.ConnectionDetails).GetProperty("Blz")!.PropertyType);
        Assert.Equal(typeof(decimal?), typeof(AccountBalance).GetProperty("MarkedTransactions")!.PropertyType);
        Assert.Equal(typeof(decimal), typeof(libfintx.Swift.SwiftStatement).GetProperty("EndBalance")!.PropertyType);
        Assert.Equal(300, (int)FinTsVersion.v300);
    }
}
