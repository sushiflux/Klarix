using System.Text;
using Klarix.Api.Localization;
using Klarix.Api.Services;

namespace Klarix.Api.Security;

// Collects per-field validation messages (camelCase property names, like the JSON the client sends)
// for the 400 validation_failed answer. The limits live in FieldRules so the numbers the client
// uses (frontend/src/pages/goals/numberRules.ts) and the server enforces are written down once.
public sealed class FieldErrors
{
    private readonly Dictionary<string, Msg> _fields = new(StringComparer.Ordinal);

    public bool IsEmpty => _fields.Count == 0;
    public IReadOnlyDictionary<string, Msg> Fields => _fields;

    // The first message per field wins, so a more basic rule (required) is not overwritten by a later one.
    // Messages are written in the language of the request when the response goes out (ApiError).
    public void Add(string field, Msg message) => _fields.TryAdd(field, message);

    // Required, trimmed text of at most `max` characters (Unicode code points, like the browser counts them).
    public void RequiredText(string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) { Add(field, Messages.Validation.Required); return; }
        OptionalText(field, value, max);
    }

    public void OptionalText(string field, string? value, int max)
    {
        if (value is not null && value.Trim().EnumerateRunes().Count() > max)
            Add(field, Messages.Validation.MaxLength.With(max));
    }

    // greaterThanZero: true = value must be > 0, false = value must be >= 0.
    public void Amount(string field, decimal value, bool greaterThanZero, decimal max = FieldRules.MaxAmount, int decimals = 2)
    {
        if (greaterThanZero ? value <= 0 : value < 0)
            Add(field, greaterThanZero ? Messages.Validation.AmountPositive : Messages.Validation.AmountNotNegative);
        else if (value > max)
            Add(field, Messages.Validation.AtMost.With(max));
        else if (value != decimal.Round(value, decimals))
            Add(field, decimals == 0 ? Messages.Validation.WholeNumbersOnly : Messages.Validation.MaxDecimals.With(decimals));
    }

    public void Rate(string field, decimal value) =>
        Amount(field, value, greaterThanZero: false, FieldRules.MaxRate, decimals: 3);

    public void IntRange(string field, int value, int min, int max)
    {
        if (value < min || value > max) Add(field, Messages.Validation.ValueRange.With(min, max));
    }

    public void Year(string field, int year)
    {
        if (year < FieldRules.MinYear || year > FieldRules.MaxYear)
            Add(field, Messages.Validation.YearRange.With(FieldRules.MinYear, FieldRules.MaxYear));
    }
}

// Input rules of the finance pages. Mirrors the live validation of the forms; a form can never
// send something the server then rejects without a hint at the field.
public static class FinanceInputValidation
{
    public static FieldErrors Goal(GoalInput i)
    {
        var e = new FieldErrors();
        e.RequiredText("name", i.Name, FieldRules.ShortNameMaxLength);
        e.Amount("targetAmount", i.TargetAmount, greaterThanZero: true);
        e.Amount("currentAmount", i.CurrentAmount, greaterThanZero: false);
        if (i.Deadline is { } d) e.Year("deadline", d.Year);
        e.OptionalText("color", i.Color, FieldRules.ColorMaxLength);
        e.OptionalText("icon", i.Icon, FieldRules.IconMaxLength);
        e.OptionalText("notes", i.Notes, FieldRules.NotesMaxLength);
        return e;
    }

    public static FieldErrors Debt(DebtInput i)
    {
        var e = new FieldErrors();
        e.RequiredText("name", i.Name, FieldRules.ShortNameMaxLength);
        e.Amount("originalAmount", i.OriginalAmount, greaterThanZero: true);
        e.Amount("remainingAmount", i.RemainingAmount, greaterThanZero: false);
        e.Rate("interestRate", i.InterestRate);
        e.Amount("monthlyPayment", i.MonthlyPayment, greaterThanZero: true);
        e.Year("startDate", i.StartDate.Year);
        e.OptionalText("notes", i.Notes, FieldRules.NotesMaxLength);
        e.OptionalText("color", i.Color, FieldRules.ColorMaxLength);

        // The intro offer is optional, but rate and months only make sense together.
        if (i.IntroInterestRate is { } introRate) e.Rate("introInterestRate", introRate);
        if (i.IntroMonths is { } months) e.IntRange("introMonths", months, 1, FieldRules.MaxIntroMonths);
        if (i.IntroInterestRate is not null && i.IntroMonths is null) e.Add("introMonths", Messages.Validation.Required);
        if (i.IntroMonths is not null && i.IntroInterestRate is null) e.Add("introInterestRate", Messages.Validation.Required);
        return e;
    }

    // The optional accountId of a goal or loan must name an account of the caller. One message for
    // "does not exist" and "belongs to someone else", so ids cannot be probed.
    public static void AccountNotOwned(FieldErrors errors, int accountId) =>
        errors.Add("accountId", Messages.Validation.AccountNotOwned.With(accountId));

    // Deposit into a goal / payment on a debt: the amount must be positive.
    public static FieldErrors PositiveAmount(decimal amount)
    {
        var e = new FieldErrors();
        e.Amount("amount", amount, greaterThanZero: true);
        return e;
    }

    // The budget row is bound directly from the body; only the planned amount is checked here
    // (category ownership and the parent-category rule are in BudgetService).
    public static FieldErrors Budget(decimal plannedAmount)
    {
        var e = new FieldErrors();
        e.Amount("plannedAmount", plannedAmount, greaterThanZero: false, FieldRules.MaxBudgetAmount);
        return e;
    }
}
