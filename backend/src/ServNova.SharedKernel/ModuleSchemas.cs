namespace ServNova.SharedKernel;

/// <summary>The PostgreSQL schema of each module (docs/architecture.md).</summary>
public static class ModuleSchemas
{
    public const string Accounts = "accounts";
    public const string Catalog = "catalog";
    public const string Matching = "matching";
    public const string Notifications = "notifications";
    public const string Payments = "payments";
    public const string Transactions = "transactions";

    public static IReadOnlyList<string> All { get; } =
        [Accounts, Catalog, Matching, Notifications, Payments, Transactions];
}
