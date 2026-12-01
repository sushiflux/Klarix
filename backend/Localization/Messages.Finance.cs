namespace Klarix.Api.Localization;

public static partial class Messages
{
    // Accounts, transactions, categories, budgets, goals, loans and the small lists around them.
    public static class Finance
    {
        public static readonly Msg AccountNotFound = new(
            "Konto nicht gefunden.",
            "Account not found.");
        public static readonly Msg GoalNotFound = new(
            "Sparziel nicht gefunden.",
            "Savings goal not found.");
        public static readonly Msg DebtNotFound = new(
            "Kredit nicht gefunden.",
            "Loan not found.");
        public static readonly Msg LenderNotFound = new(
            "Kreditgeber nicht gefunden.",
            "Lender not found.");
        public static readonly Msg PaymentMethodNotFound = new(
            "Zahlungsart nicht gefunden.",
            "Payment method not found.");
        public static readonly Msg RecurringNotFound = new(
            "Wiederkehrende Buchung nicht gefunden.",
            "Recurring booking not found.");
        public static readonly Msg TransactionNotFound = new(
            "Transaktion {0} nicht gefunden.",
            "Transaction {0} not found.");
        public static readonly Msg TransactionLocked = new(
            "Transaktionen auf FinTS-verknüpften Konten können nicht gelöscht werden.",
            "Transactions on FinTS-linked accounts cannot be deleted.");

        // A reference in a request that points at something the caller may not use. The same text
        // for "does not exist" and "belongs to someone else", so ids cannot be probed.
        public static readonly Msg ForeignAccount = new(
            "Konto {0} wurde nicht gefunden oder gehört nicht zu deinem Konto.",
            "Account {0} was not found or does not belong to you.");
        public static readonly Msg ForeignCategory = new(
            "Kategorie {0} wurde nicht gefunden oder gehört nicht zu deinem Konto.",
            "Category {0} was not found or does not belong to you.");
        public static readonly Msg ForeignDebt = new(
            "Kredit {0} wurde nicht gefunden oder gehört nicht zu deinem Konto.",
            "Loan {0} was not found or does not belong to you.");
        public static readonly Msg ForeignLender = new(
            "Kreditgeber {0} wurde nicht gefunden oder gehört nicht zu deinem Konto.",
            "Lender {0} was not found or does not belong to you.");
        public static readonly Msg ForeignTransaction = new(
            "Transaktion {0} wurde nicht gefunden oder gehört nicht zu deinem Konto.",
            "Transaction {0} was not found or does not belong to you.");

        // Categories (two levels: top-level category and subcategory).
        public static readonly Msg CategoryNotFoundOrFixed = new(
            "Kategorie nicht gefunden oder nicht änderbar (Standardkategorien sind fest).",
            "Category not found or cannot be changed (default categories are fixed).");
        public static readonly Msg CategoryOwnParent = new(
            "Eine Kategorie kann nicht ihre eigene Oberkategorie sein.",
            "A category cannot be its own parent category.");
        public static readonly Msg CategoryParentNotFound = new(
            "Die gewählte Oberkategorie wurde nicht gefunden.",
            "The selected parent category was not found.");
        public static readonly Msg CategoryOnlyTwoLevels = new(
            "Eine Unterkategorie kann nicht selbst Oberkategorie sein (nur 2 Ebenen erlaubt).",
            "A subcategory cannot be a parent category itself (only 2 levels allowed).");
        public static readonly Msg CategoryHasChildrenCannotNest = new(
            "Diese Kategorie hat Unterkategorien und kann daher nicht selbst zur Unterkategorie werden.",
            "This category has subcategories and therefore cannot become a subcategory itself.");
        public static readonly Msg CategoryHasBudgetCannotNest = new(
            "Diese Kategorie hat ein Budget und kann daher nicht zur Unterkategorie werden.",
            "This category has a budget and therefore cannot become a subcategory.");
        public static readonly Msg CategoryHasChildrenCannotDelete = new(
            "Diese Kategorie hat Unterkategorien. Bitte zuerst löschen oder verschieben.",
            "This category has subcategories. Please delete or move them first.");

        public static readonly Msg BudgetOnlyTopLevel = new(
            "Budgets können nur für Oberkategorien angelegt werden, nicht für Unterkategorien.",
            "Budgets can only be created for top-level categories, not for subcategories.");

        // Payment methods, lenders, thresholds.
        public static readonly Msg LenderNameEmpty = new(
            "Der Name des Kreditgebers darf nicht leer sein.",
            "The lender name must not be empty.");
        public static readonly Msg PaymentMethodNameEmpty = new(
            "Der Name der Zahlungsart darf nicht leer sein.",
            "The payment method name must not be empty.");
        public static readonly Msg NameIconColorLimits = new(
            "Name höchstens {0}, Icon höchstens {1}, Farbe höchstens {2} Zeichen.",
            "Name at most {0}, icon at most {1}, colour at most {2} characters.");
        public static readonly Msg ThresholdTextLimits = new(
            "Metrik und Alias dürfen höchstens {0} Zeichen lang sein.",
            "Metric and alias may be at most {0} characters long.");
        public static readonly Msg ThresholdOrder = new(
            "Warnschwelle muss kleiner als die kritische Schwelle sein, beide zwischen 1 und 100.",
            "The warning threshold must be lower than the critical threshold, both between 1 and 100.");
    }
}
