using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Sqlite;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ActivityLogs",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: true),
                Username = table.Column<string>(type: "TEXT", nullable: false),
                Action = table.Column<string>(type: "TEXT", nullable: false),
                Category = table.Column<string>(type: "TEXT", nullable: false),
                OccurredAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                TargetUserId = table.Column<int>(type: "INTEGER", nullable: true),
                TargetName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                Detail = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ActivityLogs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SystemSettings",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SystemSettings", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Username = table.Column<string>(type: "TEXT", nullable: false),
                NormalizedUsername = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                PasswordHash = table.Column<string>(type: "TEXT", nullable: false),
                DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", nullable: false),
                Role = table.Column<string>(type: "TEXT", nullable: false),
                PlayDashboardAnimations = table.Column<bool>(type: "INTEGER", nullable: false),
                DashboardLayoutJson = table.Column<string>(type: "TEXT", nullable: true),
                IconPack = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                LastLoginAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                MustChangePassword = table.Column<bool>(type: "INTEGER", nullable: false),
                SessionVersion = table.Column<int>(type: "INTEGER", nullable: false),
                WhatsNewSeenVersion = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                DefaultListsSeededAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                CountdownEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                CountdownItemsJson = table.Column<string>(type: "TEXT", nullable: true),
                TwoFactorEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                TwoFactorSecret = table.Column<string>(type: "TEXT", nullable: true),
                TwoFactorRecoveryCodesJson = table.Column<string>(type: "TEXT", nullable: true),
                TwoFactorLastTimeStep = table.Column<long>(type: "INTEGER", nullable: true),
                TwoFactorPendingSecret = table.Column<string>(type: "TEXT", nullable: true),
                WebAuthnUserHandle = table.Column<byte[]>(type: "BLOB", nullable: true),
                MlModelTrainedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                MlModelTrainedTxCount = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Accounts",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Color = table.Column<string>(type: "TEXT", nullable: false),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                CurrentBalance = table.Column<decimal>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Accounts", x => x.Id);
                table.ForeignKey(
                    name: "FK_Accounts_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BankConnections",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                BankName = table.Column<string>(type: "TEXT", nullable: false),
                BlzCode = table.Column<int>(type: "INTEGER", nullable: false),
                FinTsUrl = table.Column<string>(type: "TEXT", nullable: false),
                EncryptedUsername = table.Column<string>(type: "TEXT", nullable: false),
                EncryptedPin = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                Bic = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankConnections", x => x.Id);
                table.ForeignKey(
                    name: "FK_BankConnections_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Color = table.Column<string>(type: "TEXT", nullable: false),
                Icon = table.Column<string>(type: "TEXT", nullable: false),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                ParentCategoryId = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
                table.ForeignKey(
                    name: "FK_Categories_Categories_ParentCategoryId",
                    column: x => x.ParentCategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Categories_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DismissedRecurringSuggestions",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Pattern = table.Column<string>(type: "TEXT", nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DismissedRecurringSuggestions", x => x.Id);
                table.ForeignKey(
                    name: "FK_DismissedRecurringSuggestions_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Lenders",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Icon = table.Column<string>(type: "TEXT", nullable: false),
                Color = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Lenders", x => x.Id);
                table.ForeignKey(
                    name: "FK_Lenders_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PaymentMethods",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Icon = table.Column<string>(type: "TEXT", nullable: false),
                Color = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PaymentMethods", x => x.Id);
                table.ForeignKey(
                    name: "FK_PaymentMethods_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RefreshTokens",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                TokenHash = table.Column<string>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                ReplacedByTokenHash = table.Column<string>(type: "TEXT", nullable: true),
                CreatedByIp = table.Column<string>(type: "TEXT", nullable: false),
                SessionVersion = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshTokens_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Thresholds",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Metric = table.Column<string>(type: "TEXT", nullable: false),
                Warn = table.Column<int>(type: "INTEGER", nullable: false),
                Crit = table.Column<int>(type: "INTEGER", nullable: false),
                Alias = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Thresholds", x => x.Id);
                table.ForeignKey(
                    name: "FK_Thresholds_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WebAuthnCredentials",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                CredentialId = table.Column<byte[]>(type: "BLOB", nullable: false),
                PublicKey = table.Column<byte[]>(type: "BLOB", nullable: false),
                SignCount = table.Column<uint>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                IsDiscoverable = table.Column<bool>(type: "INTEGER", nullable: false),
                AaGuid = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                LastUsedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WebAuthnCredentials", x => x.Id);
                table.ForeignKey(
                    name: "FK_WebAuthnCredentials_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Goals",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                TargetAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                CurrentAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                Deadline = table.Column<DateTime>(type: "TEXT", nullable: true),
                Color = table.Column<string>(type: "TEXT", nullable: false),
                Icon = table.Column<string>(type: "TEXT", nullable: false),
                Notes = table.Column<string>(type: "TEXT", nullable: false),
                AccountId = table.Column<int>(type: "INTEGER", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Goals", x => x.Id);
                table.ForeignKey(
                    name: "FK_Goals_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Goals_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BankConnectionAccounts",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                BankConnectionId = table.Column<int>(type: "INTEGER", nullable: false),
                AccountId = table.Column<int>(type: "INTEGER", nullable: true),
                BankAccountNumber = table.Column<string>(type: "TEXT", nullable: false),
                Iban = table.Column<string>(type: "TEXT", nullable: true),
                Bic = table.Column<string>(type: "TEXT", nullable: true),
                SubAccount = table.Column<int>(type: "INTEGER", nullable: true),
                LastSync = table.Column<DateTime>(type: "TEXT", nullable: true),
                SyncStatus = table.Column<int>(type: "INTEGER", nullable: false),
                LastError = table.Column<string>(type: "TEXT", nullable: true),
                LastErrorEn = table.Column<string>(type: "TEXT", nullable: true),
                LastErrorCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                LastBankBalance = table.Column<decimal>(type: "TEXT", nullable: true),
                LastPendingAmount = table.Column<decimal>(type: "TEXT", nullable: true),
                LastUpcomingAmount = table.Column<decimal>(type: "TEXT", nullable: true),
                LastImportedCount = table.Column<int>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankConnectionAccounts", x => x.Id);
                table.ForeignKey(
                    name: "FK_BankConnectionAccounts_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_BankConnectionAccounts_BankConnections_BankConnectionId",
                    column: x => x.BankConnectionId,
                    principalTable: "BankConnections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Budgets",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                PlannedAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                Month = table.Column<int>(type: "INTEGER", nullable: false),
                Year = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Budgets", x => x.Id);
                table.ForeignKey(
                    name: "FK_Budgets_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Budgets_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CategoryRules",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Pattern = table.Column<string>(type: "TEXT", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: true),
                MatchCount = table.Column<int>(type: "INTEGER", nullable: false),
                LastUsed = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CategoryRules", x => x.Id);
                table.ForeignKey(
                    name: "FK_CategoryRules_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_CategoryRules_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Debts",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                OriginalAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                RemainingAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                InterestRate = table.Column<decimal>(type: "TEXT", precision: 6, scale: 3, nullable: false),
                IntroInterestRate = table.Column<decimal>(type: "TEXT", precision: 6, scale: 3, nullable: true),
                IntroMonths = table.Column<int>(type: "INTEGER", nullable: true),
                MonthlyPayment = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                StartDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                AccountId = table.Column<int>(type: "INTEGER", nullable: true),
                LenderId = table.Column<int>(type: "INTEGER", nullable: true),
                Notes = table.Column<string>(type: "TEXT", nullable: true),
                Color = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Debts", x => x.Id);
                table.ForeignKey(
                    name: "FK_Debts_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Debts_Lenders_LenderId",
                    column: x => x.LenderId,
                    principalTable: "Lenders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Debts_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Transactions",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                Description = table.Column<string>(type: "TEXT", nullable: false),
                Date = table.Column<DateTime>(type: "TEXT", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: true),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Notes = table.Column<string>(type: "TEXT", nullable: false),
                AccountId = table.Column<int>(type: "INTEGER", nullable: true),
                DebtId = table.Column<int>(type: "INTEGER", nullable: true),
                IsBankSynced = table.Column<bool>(type: "INTEGER", nullable: false),
                IsPending = table.Column<bool>(type: "INTEGER", nullable: false),
                RecipientIban = table.Column<string>(type: "TEXT", nullable: true),
                RecipientBic = table.Column<string>(type: "TEXT", nullable: true),
                MandateReference = table.Column<string>(type: "TEXT", nullable: true),
                CreditorId = table.Column<string>(type: "TEXT", nullable: true),
                EndToEndReference = table.Column<string>(type: "TEXT", nullable: true),
                CustomerReference = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Transactions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Transactions_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Transactions_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Transactions_Debts_DebtId",
                    column: x => x.DebtId,
                    principalTable: "Debts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Transactions_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RecurringTransactions",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                Description = table.Column<string>(type: "TEXT", nullable: false),
                Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                Type = table.Column<string>(type: "TEXT", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: true),
                AccountId = table.Column<int>(type: "INTEGER", nullable: true),
                DayOfMonth = table.Column<int>(type: "INTEGER", nullable: true),
                EndDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                SourceTransactionId = table.Column<int>(type: "INTEGER", nullable: true),
                RecipientIban = table.Column<string>(type: "TEXT", nullable: true),
                RecipientBic = table.Column<string>(type: "TEXT", nullable: true),
                MandateReference = table.Column<string>(type: "TEXT", nullable: true),
                CreditorId = table.Column<string>(type: "TEXT", nullable: true),
                EndToEndReference = table.Column<string>(type: "TEXT", nullable: true),
                CustomerReference = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecurringTransactions", x => x.Id);
                table.ForeignKey(
                    name: "FK_RecurringTransactions_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_RecurringTransactions_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_RecurringTransactions_Transactions_SourceTransactionId",
                    column: x => x.SourceTransactionId,
                    principalTable: "Transactions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_RecurringTransactions_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Accounts_UserId",
            table: "Accounts",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_ActivityLogs_OccurredAt",
            table: "ActivityLogs",
            column: "OccurredAt");

        migrationBuilder.CreateIndex(
            name: "IX_BankConnectionAccounts_AccountId",
            table: "BankConnectionAccounts",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_BankConnectionAccounts_BankConnectionId",
            table: "BankConnectionAccounts",
            column: "BankConnectionId");

        migrationBuilder.CreateIndex(
            name: "IX_BankConnections_UserId",
            table: "BankConnections",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Budgets_CategoryId",
            table: "Budgets",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Budgets_UserId",
            table: "Budgets",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_ParentCategoryId",
            table: "Categories",
            column: "ParentCategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_UserId",
            table: "Categories",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_CategoryRules_CategoryId",
            table: "CategoryRules",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_CategoryRules_UserId_Pattern",
            table: "CategoryRules",
            columns: new[] { "UserId", "Pattern" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Debts_AccountId",
            table: "Debts",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_Debts_LenderId",
            table: "Debts",
            column: "LenderId");

        migrationBuilder.CreateIndex(
            name: "IX_Debts_UserId",
            table: "Debts",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_DismissedRecurringSuggestions_UserId_Pattern_Amount",
            table: "DismissedRecurringSuggestions",
            columns: new[] { "UserId", "Pattern", "Amount" });

        migrationBuilder.CreateIndex(
            name: "IX_Goals_AccountId",
            table: "Goals",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_Goals_UserId",
            table: "Goals",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Lenders_UserId",
            table: "Lenders",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_PaymentMethods_UserId",
            table: "PaymentMethods",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_RecurringTransactions_AccountId",
            table: "RecurringTransactions",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_RecurringTransactions_CategoryId",
            table: "RecurringTransactions",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_RecurringTransactions_SourceTransactionId",
            table: "RecurringTransactions",
            column: "SourceTransactionId");

        migrationBuilder.CreateIndex(
            name: "IX_RecurringTransactions_UserId",
            table: "RecurringTransactions",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_TokenHash",
            table: "RefreshTokens",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId",
            table: "RefreshTokens",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Thresholds_UserId",
            table: "Thresholds",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_AccountId",
            table: "Transactions",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_CategoryId",
            table: "Transactions",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_DebtId",
            table: "Transactions",
            column: "DebtId");

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_EndToEndReference",
            table: "Transactions",
            column: "EndToEndReference");

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_MandateReference",
            table: "Transactions",
            column: "MandateReference");

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_UserId_Date",
            table: "Transactions",
            columns: new[] { "UserId", "Date" });

        migrationBuilder.CreateIndex(
            name: "IX_Users_NormalizedUsername",
            table: "Users",
            column: "NormalizedUsername",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WebAuthnCredentials_CredentialId",
            table: "WebAuthnCredentials",
            column: "CredentialId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WebAuthnCredentials_UserId",
            table: "WebAuthnCredentials",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ActivityLogs");

        migrationBuilder.DropTable(
            name: "BankConnectionAccounts");

        migrationBuilder.DropTable(
            name: "Budgets");

        migrationBuilder.DropTable(
            name: "CategoryRules");

        migrationBuilder.DropTable(
            name: "DismissedRecurringSuggestions");

        migrationBuilder.DropTable(
            name: "Goals");

        migrationBuilder.DropTable(
            name: "PaymentMethods");

        migrationBuilder.DropTable(
            name: "RecurringTransactions");

        migrationBuilder.DropTable(
            name: "RefreshTokens");

        migrationBuilder.DropTable(
            name: "SystemSettings");

        migrationBuilder.DropTable(
            name: "Thresholds");

        migrationBuilder.DropTable(
            name: "WebAuthnCredentials");

        migrationBuilder.DropTable(
            name: "BankConnections");

        migrationBuilder.DropTable(
            name: "Transactions");

        migrationBuilder.DropTable(
            name: "Categories");

        migrationBuilder.DropTable(
            name: "Debts");

        migrationBuilder.DropTable(
            name: "Accounts");

        migrationBuilder.DropTable(
            name: "Lenders");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
