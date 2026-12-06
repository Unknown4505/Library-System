using System.Data;
using System.Text.Json;
using BookKiosk.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

var server = args.Skip(1).FirstOrDefault(a => a.StartsWith("--server=", StringComparison.OrdinalIgnoreCase))?[9..]
    ?? @"MSI\SQLEXPRESS02";
if (server != "." && !server.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
    && !server.StartsWith(Environment.MachineName + @"\", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Demo seeding is limited to a local SQL Server instance.");
const string DevDatabase = "BookKiosk_Dev";
var command = args.FirstOrDefault()?.ToLowerInvariant() ?? "preflight";
var connection = $"Server={server};Database={DevDatabase};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

if (command == "preflight")
{
    var result = await Safety.PreflightAsync(connection, backup: args.Contains("--backup"));
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    return result.Safe ? 0 : 2;
}

if (command == "seed-qa")
{
    var report = await SeedRunner.RunDisposableQaAsync(server);
    Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    return report.Success ? 0 : 3;
}

if (command == "seed-dev")
{
    var preflight = await Safety.PreflightAsync(connection, backup: false);
    if (!preflight.Safe) throw new InvalidOperationException("Dev safety gate failed; seed aborted.");
    var report = await SeedRunner.ResetSeedValidateAsync(connection, "BookKiosk_Dev");
    Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    return report.Success ? 0 : 4;
}

if (command == "init-dev")
{
    var report = await SeedRunner.CreateNewDevAsync(server);
    Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    return report.Success ? 0 : 4;
}

if (command == "validate-dev")
{
    var preflight = await Safety.PreflightAsync(connection, backup: false);
    if (!preflight.Safe) throw new InvalidOperationException("Dev safety gate failed; validation aborted.");
    var report = await SeedRunner.ValidateExistingAsync(connection, DevDatabase);
    Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    return report.Success ? 0 : 5;
}

Console.Error.WriteLine("Supported commands: preflight [--backup], init-dev, seed-qa, seed-dev, validate-dev [--server=.] ");
return 64;

static class Safety
{
    public static async Task<PreflightResult> PreflightAsync(string connectionString, bool backup)
    {
        var result = new PreflightResult();
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT CAST(SERVERPROPERTY('ServerName') AS nvarchar(256)), DB_NAME(), CAST(DATABASEPROPERTYEX(DB_NAME(), 'Status') AS nvarchar(50))";
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            result.Server = reader.GetString(0);
            result.Database = reader.GetString(1);
            result.Status = reader.GetString(2);
        }

        result.PendingMigrations = Array.Empty<string>();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
        await using (var context = new ApplicationDbContext(options))
        {
            result.AppliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
            result.PendingMigrations = (await context.Database.GetPendingMigrationsAsync()).ToArray();
            result.Counts = await ReadCountsAsync(context);
        }

        result.Safe = (result.Server.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
            || result.Server.StartsWith(Environment.MachineName + @"\", StringComparison.OrdinalIgnoreCase))
            && result.Database == "BookKiosk_Dev" && result.Status == "ONLINE" && result.PendingMigrations.Length == 0;
        if (!result.Safe || !backup) return result;

        await using var pathCommand = connection.CreateCommand();
        pathCommand.CommandText = "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000))";
        var root = Convert.ToString(await pathCommand.ExecuteScalarAsync());
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("SQL Server did not expose InstanceDefaultBackupPath.");
        var file = Path.Combine(root, $"BookKiosk_Dev_before_demo_seed_{DateTime.Now:yyyyMMdd_HHmmss}.bak");
        if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file), @"^BookKiosk_Dev_before_demo_seed_\d{8}_\d{6}\.bak$"))
            throw new InvalidOperationException("Unsafe backup filename.");

        await using (var backupCommand = connection.CreateCommand())
        {
            backupCommand.CommandTimeout = 600;
            backupCommand.CommandText = $"BACKUP DATABASE [{result.Database}] TO DISK=@path WITH COPY_ONLY, INIT, CHECKSUM, STATS=10; RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM";
            backupCommand.Parameters.AddWithValue("@path", file);
            await backupCommand.ExecuteNonQueryAsync();
        }
        result.BackupPath = file;
        result.BackupVerified = true;
        return result;
    }

    private static async Task<Dictionary<string, long>> ReadCountsAsync(ApplicationDbContext db) => new()
    {
        ["Categories"] = await db.Categories.LongCountAsync(), ["Areas"] = await db.Areas.LongCountAsync(),
        ["Books"] = await db.Books.LongCountAsync(), ["Users"] = await db.Users.LongCountAsync(),
        ["Members"] = await db.Members.LongCountAsync(), ["PointTransactions"] = await db.PointTransactions.LongCountAsync(),
        ["Employees"] = await db.Employees.LongCountAsync(), ["SalaryPayments"] = await db.SalaryPayments.LongCountAsync(),
        ["WorkShifts"] = await db.WorkShifts.LongCountAsync(), ["EmployeeShiftAssignments"] = await db.EmployeeShiftAssignments.LongCountAsync(),
        ["Suppliers"] = await db.Suppliers.LongCountAsync(), ["ImportReceipts"] = await db.ImportReceipts.LongCountAsync(),
        ["ImportReceiptDetails"] = await db.ImportReceiptDetails.LongCountAsync(), ["Orders"] = await db.Orders.LongCountAsync(),
        ["OrderDetails"] = await db.OrderDetails.LongCountAsync(), ["PaymentTransactions"] = await db.PaymentTransactions.LongCountAsync(),
        ["Promotions"] = await db.Promotions.LongCountAsync(), ["PromotionOrderDiscounts"] = await db.PromotionOrderDiscounts.LongCountAsync(),
        ["PromotionProductDiscounts"] = await db.PromotionProductDiscounts.LongCountAsync(), ["Kiosks"] = await db.Kiosks.LongCountAsync(),
        ["KioskIncidents"] = await db.KioskIncidents.LongCountAsync()
    };
}

sealed class PreflightResult
{
    public string Server { get; set; } = "";
    public string Database { get; set; } = "";
    public string Status { get; set; } = "";
    public bool Safe { get; set; }
    public string[] AppliedMigrations { get; set; } = Array.Empty<string>();
    public string[] PendingMigrations { get; set; } = Array.Empty<string>();
    public Dictionary<string, long> Counts { get; set; } = new();
    public string? BackupPath { get; set; }
    public bool BackupVerified { get; set; }
}
