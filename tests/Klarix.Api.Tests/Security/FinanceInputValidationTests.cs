using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Security;

// Input limits of goals, loans and budgets. The numbers are written out here on
// purpose: if FieldRules changes, the contract with the frontend changes and this test has to be touched.
public class FinanceInputValidationTests
{
    private const decimal MaxAmount = 1_000_000_000_000m;

    private static GoalInput ValidGoal(
        string name = "Urlaub", decimal target = 1000m, decimal current = 0m, DateTime? deadline = null,
        string color = "#112233", string icon = "flight", string notes = "") =>
        new(name, target, current, deadline, color, icon, notes);

    private static DebtInput ValidDebt(
        string name = "Auto", decimal original = 10000m, decimal remaining = 5000m, decimal rate = 3.5m,
        decimal? introRate = null, int? introMonths = null, decimal monthly = 250m,
        DateOnly? start = null, string? notes = null, string color = "#112233") =>
        new(name, original, remaining, rate, introRate, introMonths, monthly,
            start ?? new DateOnly(2024, 1, 1), notes, color, null);

    private static void AssertFieldOnly(FieldErrors errors, string field)
    {
        Assert.False(errors.IsEmpty);
        Assert.Equal([field], errors.Fields.Keys);
    }

    // --- Goals ---------------------------------------------------------------------------------

    [Fact]
    public void A_normal_goal_is_valid()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(deadline: new DateTime(2030, 6, 1), notes: "x")).IsEmpty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_goal_name_is_required_after_trimming(string name)
    {
        var e = FinanceInputValidation.Goal(ValidGoal(name: name));
        AssertFieldOnly(e, "name");
        Assert.Equal("Pflichtfeld.", e.Fields["name"].ToString());
    }

    [Fact]
    public void A_goal_name_may_have_100_characters_but_not_101()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(name: new string('a', 100))).IsEmpty);

        var e = FinanceInputValidation.Goal(ValidGoal(name: new string('a', 101)));
        AssertFieldOnly(e, "name");
        Assert.Equal("Höchstens 100 Zeichen erlaubt.", e.Fields["name"].ToString());
    }

    [Fact]
    public void Surrounding_blanks_do_not_count_towards_the_length()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(name: "  " + new string('a', 100) + "  ")).IsEmpty);
    }

    [Fact]
    public void Length_counts_code_points_not_UTF16_units()
    {
        // U+1F600 is one code point but two UTF-16 chars: 100 of them are allowed, 101 are not.
        Assert.True(FinanceInputValidation.Goal(ValidGoal(name: string.Concat(Enumerable.Repeat("\U0001F600", 100)))).IsEmpty);
        AssertFieldOnly(FinanceInputValidation.Goal(ValidGoal(name: string.Concat(Enumerable.Repeat("\U0001F600", 101)))), "name");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(0.01, true)]
    public void The_goal_target_must_be_greater_than_zero(double value, bool valid)
    {
        var e = FinanceInputValidation.Goal(ValidGoal(target: Decimals.FromLiteral(value)));
        Assert.Equal(valid, e.IsEmpty);
        if (!valid)
        {
            AssertFieldOnly(e, "targetAmount");
            Assert.Equal("Der Betrag muss größer als 0 sein.", e.Fields["targetAmount"].ToString());
        }
    }

    [Fact]
    public void The_goal_current_amount_may_be_zero_but_not_negative()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(current: 0m)).IsEmpty);

        var e = FinanceInputValidation.Goal(ValidGoal(current: -0.01m));
        AssertFieldOnly(e, "currentAmount");
        Assert.Equal("Der Betrag darf nicht negativ sein.", e.Fields["currentAmount"].ToString());
    }

    [Fact]
    public void Goal_amounts_are_capped_at_one_trillion()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(target: MaxAmount, current: MaxAmount)).IsEmpty);

        var e = FinanceInputValidation.Goal(ValidGoal(target: MaxAmount + 0.01m, current: MaxAmount + 1m));
        Assert.Equal("Höchstens 1000000000000 erlaubt.", e.Fields["targetAmount"].ToString());
        Assert.Equal("Höchstens 1000000000000 erlaubt.", e.Fields["currentAmount"].ToString());
    }

    [Fact]
    public void Goal_amounts_have_at_most_two_decimals()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(target: 10.99m)).IsEmpty);

        var e = FinanceInputValidation.Goal(ValidGoal(target: 10.999m));
        AssertFieldOnly(e, "targetAmount");
        Assert.Equal("Höchstens 2 Nachkommastellen erlaubt.", e.Fields["targetAmount"].ToString());
    }

    [Fact]
    public void Trailing_zeros_beyond_two_decimals_are_accepted()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(target: 10.500m)).IsEmpty);
    }

    [Theory]
    [InlineData(1900, 1, 1, true)]
    [InlineData(1899, 12, 31, false)]
    [InlineData(9999, 12, 31, true)]
    [InlineData(1, 1, 1, false)]
    public void The_goal_deadline_year_is_between_1900_and_9999(int year, int month, int day, bool valid)
    {
        var e = FinanceInputValidation.Goal(ValidGoal(deadline: new DateTime(year, month, day)));
        Assert.Equal(valid, e.IsEmpty);
        if (!valid)
        {
            AssertFieldOnly(e, "deadline");
            Assert.Equal("Das Jahr muss zwischen 1900 und 9999 liegen.", e.Fields["deadline"].ToString());
        }
    }

    [Fact]
    public void A_goal_without_a_deadline_is_valid()
    {
        Assert.True(FinanceInputValidation.Goal(ValidGoal(deadline: null)).IsEmpty);
    }

    [Theory]
    [InlineData("notes", 500)]
    [InlineData("color", 32)]
    [InlineData("icon", 64)]
    public void Goal_text_fields_have_their_own_limits(string field, int max)
    {
        GoalInput Build(int length)
        {
            var text = new string('x', length);
            return field switch
            {
                "notes" => ValidGoal(notes: text),
                "color" => ValidGoal(color: text),
                _       => ValidGoal(icon: text),
            };
        }

        Assert.True(FinanceInputValidation.Goal(Build(max)).IsEmpty);

        var e = FinanceInputValidation.Goal(Build(max + 1));
        AssertFieldOnly(e, field);
        Assert.Equal($"Höchstens {max} Zeichen erlaubt.", e.Fields[field].ToString());
    }

    [Fact]
    public void Every_wrong_goal_field_is_reported_at_once()
    {
        var e = FinanceInputValidation.Goal(ValidGoal(name: "", target: 0m, current: -1m, notes: new string('n', 501)));

        Assert.Equal(["currentAmount", "name", "notes", "targetAmount"], e.Fields.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_first_message_per_field_wins()
    {
        var e = new FieldErrors();
        e.Add("name", new Msg("first", "first-en"));
        e.Add("name", new Msg("second", "second-en"));

        Assert.Equal("first", e.Fields["name"].ToString());
    }

    // --- Loans ---------------------------------------------------------------------------------

    [Fact]
    public void A_normal_loan_is_valid()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(notes: "Rate am 1.")).IsEmpty);
    }

    [Fact]
    public void A_loan_name_is_required_and_capped_at_100_characters()
    {
        Assert.Equal("Pflichtfeld.", FinanceInputValidation.Debt(ValidDebt(name: " ")).Fields["name"].ToString());
        Assert.True(FinanceInputValidation.Debt(ValidDebt(name: new string('a', 100))).IsEmpty);
        Assert.Equal("Höchstens 100 Zeichen erlaubt.", FinanceInputValidation.Debt(ValidDebt(name: new string('a', 101))).Fields["name"].ToString());
    }

    [Theory]
    [InlineData("originalAmount")]
    [InlineData("monthlyPayment")]
    public void Original_amount_and_monthly_payment_must_be_greater_than_zero(string field)
    {
        var e = FinanceInputValidation.Debt(field == "originalAmount" ? ValidDebt(original: 0m) : ValidDebt(monthly: 0m));

        AssertFieldOnly(e, field);
        Assert.Equal("Der Betrag muss größer als 0 sein.", e.Fields[field].ToString());
    }

    [Fact]
    public void The_remaining_amount_may_be_zero_and_is_not_compared_with_the_original_amount()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(remaining: 0m)).IsEmpty);
        Assert.True(FinanceInputValidation.Debt(ValidDebt(original: 100m, remaining: 5000m)).IsEmpty);

        var e = FinanceInputValidation.Debt(ValidDebt(remaining: -1m));
        AssertFieldOnly(e, "remainingAmount");
    }

    [Fact]
    public void Loan_amounts_are_capped_and_have_two_decimals()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(original: MaxAmount, remaining: MaxAmount, monthly: MaxAmount)).IsEmpty);

        var tooBig = FinanceInputValidation.Debt(ValidDebt(original: MaxAmount + 1m, remaining: MaxAmount + 1m, monthly: MaxAmount + 1m));
        Assert.Equal(["monthlyPayment", "originalAmount", "remainingAmount"], tooBig.Fields.Keys.Order(StringComparer.Ordinal));

        var decimals = FinanceInputValidation.Debt(ValidDebt(monthly: 99.999m));
        Assert.Equal("Höchstens 2 Nachkommastellen erlaubt.", decimals.Fields["monthlyPayment"].ToString());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(999.999, true)]
    [InlineData(1000, false)]
    [InlineData(-0.001, false)]
    public void The_interest_rate_is_between_0_and_999_999(double rate, bool valid)
    {
        var e = FinanceInputValidation.Debt(ValidDebt(rate: Decimals.FromLiteral(rate)));
        Assert.Equal(valid, e.IsEmpty);
        if (!valid) AssertFieldOnly(e, "interestRate");
    }

    [Fact]
    public void The_interest_rate_has_at_most_three_decimals()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(rate: 3.125m)).IsEmpty);

        var e = FinanceInputValidation.Debt(ValidDebt(rate: 3.1255m));
        AssertFieldOnly(e, "interestRate");
        Assert.Equal("Höchstens 3 Nachkommastellen erlaubt.", e.Fields["interestRate"].ToString());
    }

    [Fact]
    public void The_intro_offer_is_optional_as_a_pair()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(introRate: null, introMonths: null)).IsEmpty);
        Assert.True(FinanceInputValidation.Debt(ValidDebt(introRate: 0m, introMonths: 12)).IsEmpty);
    }

    [Fact]
    public void An_intro_rate_without_months_asks_for_the_months()
    {
        var e = FinanceInputValidation.Debt(ValidDebt(introRate: 1.5m, introMonths: null));

        AssertFieldOnly(e, "introMonths");
        Assert.Equal("Pflichtfeld.", e.Fields["introMonths"].ToString());
    }

    [Fact]
    public void Intro_months_without_a_rate_ask_for_the_rate()
    {
        var e = FinanceInputValidation.Debt(ValidDebt(introRate: null, introMonths: 12));

        AssertFieldOnly(e, "introInterestRate");
        Assert.Equal("Pflichtfeld.", e.Fields["introInterestRate"].ToString());
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1200, true)]
    [InlineData(0, false)]
    [InlineData(1201, false)]
    [InlineData(-5, false)]
    public void Intro_months_are_a_whole_number_from_1_to_1200(int months, bool valid)
    {
        var e = FinanceInputValidation.Debt(ValidDebt(introRate: 1m, introMonths: months));
        Assert.Equal(valid, e.IsEmpty);
        if (!valid)
        {
            AssertFieldOnly(e, "introMonths");
            Assert.Equal("Erlaubt sind Werte von 1 bis 1200.", e.Fields["introMonths"].ToString());
        }
    }

    [Fact]
    public void The_intro_rate_follows_the_same_rate_limits()
    {
        var e = FinanceInputValidation.Debt(ValidDebt(introRate: 1000m, introMonths: 6));
        AssertFieldOnly(e, "introInterestRate");
    }

    [Fact]
    public void The_loan_start_date_year_is_between_1900_and_9999()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(start: new DateOnly(1900, 1, 1))).IsEmpty);
        Assert.True(FinanceInputValidation.Debt(ValidDebt(start: new DateOnly(9999, 12, 31))).IsEmpty);

        var e = FinanceInputValidation.Debt(ValidDebt(start: new DateOnly(1899, 12, 31)));
        AssertFieldOnly(e, "startDate");
        Assert.Equal("Das Jahr muss zwischen 1900 und 9999 liegen.", e.Fields["startDate"].ToString());
    }

    [Theory]
    [InlineData("notes", 500)]
    [InlineData("color", 32)]
    public void Loan_text_fields_have_their_own_limits(string field, int max)
    {
        DebtInput Build(int length) => field == "notes"
            ? ValidDebt(notes: new string('x', length))
            : ValidDebt(color: new string('x', length));

        Assert.True(FinanceInputValidation.Debt(Build(max)).IsEmpty);
        AssertFieldOnly(FinanceInputValidation.Debt(Build(max + 1)), field);
    }

    [Fact]
    public void Loan_notes_may_be_missing()
    {
        Assert.True(FinanceInputValidation.Debt(ValidDebt(notes: null)).IsEmpty);
    }

    // --- Deposit / payment ---------------------------------------------------------------------

    [Theory]
    [InlineData(0.01, true)]
    [InlineData(1000000000000, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(1000000000000.01, false)]
    [InlineData(1.005, false)]
    public void A_deposit_or_payment_amount_is_positive_capped_and_has_two_decimals(double amount, bool valid)
    {
        var e = FinanceInputValidation.PositiveAmount(Decimals.FromLiteral(amount));

        Assert.Equal(valid, e.IsEmpty);
        if (!valid) AssertFieldOnly(e, "amount");
    }

    // --- Budgets -------------------------------------------------------------------------------

    [Fact]
    public void A_budget_may_be_zero_but_not_negative()
    {
        Assert.True(FinanceInputValidation.Budget(0m).IsEmpty);

        var e = FinanceInputValidation.Budget(-0.01m);
        AssertFieldOnly(e, "plannedAmount");
        Assert.Equal("Der Betrag darf nicht negativ sein.", e.Fields["plannedAmount"].ToString());
    }

    [Fact]
    public void A_budget_is_capped_at_the_largest_decimal_18_2_and_has_two_decimals()
    {
        Assert.True(FinanceInputValidation.Budget(9_999_999_999_999_999.99m).IsEmpty);
        Assert.True(FinanceInputValidation.Budget(5_000_000_000_000m).IsEmpty, "far above the 1 trillion cap of goals");

        var tooBig = FinanceInputValidation.Budget(10_000_000_000_000_000m);
        AssertFieldOnly(tooBig, "plannedAmount");
        Assert.StartsWith("Höchstens ", tooBig.Fields["plannedAmount"].ToString());

        var decimals = FinanceInputValidation.Budget(10.123m);
        Assert.Equal("Höchstens 2 Nachkommastellen erlaubt.", decimals.Fields["plannedAmount"].ToString());
    }

    // --- FieldRules constants (the numbers the frontend copy has to match) ---------------------

    [Fact]
    public void The_limits_match_the_contract_of_section_18()
    {
        Assert.Equal(100, FieldRules.ShortNameMaxLength);
        Assert.Equal(500, FieldRules.NotesMaxLength);
        Assert.Equal(32, FieldRules.ColorMaxLength);
        Assert.Equal(64, FieldRules.IconMaxLength);
        Assert.Equal(1_000_000_000_000m, FieldRules.MaxAmount);
        Assert.Equal(999.999m, FieldRules.MaxRate);
        Assert.Equal(1200, FieldRules.MaxIntroMonths);
        Assert.Equal(1900, FieldRules.MinYear);
        Assert.Equal(9999, FieldRules.MaxYear);
        Assert.Equal(9_999_999_999_999_999.99m, FieldRules.MaxBudgetAmount);
    }
}
