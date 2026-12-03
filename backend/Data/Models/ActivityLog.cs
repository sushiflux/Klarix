namespace Klarix.Api.Data.Models;

public class ActivityLog
{
    public int      Id         { get; set; }
    public int?     UserId     { get; set; }
    public string   Username   { get; set; } = "";
    public string   Action     { get; set; } = "";
    public string   Category   { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    // Who or what the action concerned, when that is not the acting user (an administrator
    // resetting another account, a role change, a deletion). Plain values, no foreign key: the
    // log must outlive the account it names.
    public int?     TargetUserId { get; set; }
    public string?  TargetName   { get; set; }
    // Short, human-readable addition ("Rolle: Benutzer -> Administrator", changed settings).
    // Never secrets, passwords or tokens.
    public string?  Detail       { get; set; }
    // Client address as the server sees it (real client IP behind a trusted proxy).
    public string?  IpAddress    { get; set; }

    public const int MaxName   = 64;
    public const int MaxDetail = 500;
    public const int MaxIp     = 64;
}

public static class LogActions
{
    // Auth
    public const string LoginSuccess = "LoginSuccess";
    public const string LoginFailed  = "LoginFailed";
    public const string LogoutSuccess = "LogoutSuccess";

    // Data
    public const string AccountCreated     = "AccountCreated";
    public const string AccountUpdated     = "AccountUpdated";
    public const string AccountDeleted     = "AccountDeleted";
    public const string TransactionUpdated = "TransactionUpdated";
    public const string TransactionDeleted = "TransactionDeleted";
    public const string TransactionsBulkDeleted  = "TransactionsBulkDeleted";
    public const string CategoryCreated    = "CategoryCreated";
    public const string CategoryUpdated    = "CategoryUpdated";
    public const string CategoryDeleted    = "CategoryDeleted";
    public const string BudgetUpdated      = "BudgetUpdated";
    public const string BudgetDeleted      = "BudgetDeleted";
    public const string GoalCreated        = "GoalCreated";
    public const string GoalUpdated        = "GoalUpdated";
    public const string GoalDeleted        = "GoalDeleted";
    public const string DebtCreated        = "DebtCreated";
    public const string DebtUpdated        = "DebtUpdated";
    public const string DebtDeleted        = "DebtDeleted";
    public const string BankSynced         = "BankSynced";
    public const string BankConnectionAdded   = "BankConnectionAdded";
    public const string BankConnectionDeleted = "BankConnectionDeleted";

    // Admin
    public const string UserCreated   = "UserCreated";
    public const string UserUpdated   = "UserUpdated";
    public const string UserDeleted   = "UserDeleted";
    public const string PasswordReset = "PasswordReset";
    public const string TwoFactorReset = "TwoFactorReset";
    public const string CountdownUpdated = "CountdownUpdated";
    public const string SettingsSaved = "SettingsSaved";
    public const string CacheFlushed  = "CacheFlushed";
    public const string RoleChanged   = "RoleChanged";
    public const string AdminSetup    = "AdminSetup";

    // Database (the move from PostgreSQL is logged once, without a user, by "Klarix"; a backup made through the admin page)
    public const string DatabaseImported = "DatabaseImported";
    public const string BackupCreated    = "BackupCreated";

    // One-click update (written by the app; the detail texts are German, like the whole log)
    public const string UpdateRequested      = "UpdateRequested";
    public const string UpdateSucceeded      = "UpdateSucceeded";
    public const string UpdateRolledBack     = "UpdateRolledBack";
    public const string UpdateFailed         = "UpdateFailed";
    public const string UpdateRollbackFailed = "UpdateRollbackFailed";

    // Security events of the signed-in user and of the sign-in itself
    public const string PasswordChanged    = "PasswordChanged";
    public const string TwoFactorEnabled   = "TwoFactorEnabled";
    public const string TwoFactorDisabled  = "TwoFactorDisabled";
    public const string PasskeyAdded       = "PasskeyAdded";
    public const string PasskeyRemoved     = "PasskeyRemoved";
    public const string RefreshTokenReuse  = "RefreshTokenReuse";
    public const string LoginLockout       = "LoginLockout";
    public const string StepUpFailed       = "StepUpFailed";
}

public static class LogCategories
{
    public const string Auth  = "Auth";
    public const string Data  = "Data";
    public const string Admin = "Admin";
    public const string Error = "Error";
}
