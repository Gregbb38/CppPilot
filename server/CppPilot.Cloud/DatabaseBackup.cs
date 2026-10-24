using System.Globalization;

namespace CppPilot.Cloud;

// Copies the database once a day into the backups folder of the data disk, keeping the most
// recent copies. A copy is made by SQLite itself, so it is consistent even while requests
// write; disk snapshots of a live database file may not be.
public sealed class DatabaseBackup : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    private readonly AccountStore store;
    private readonly string directory;
    private readonly int keep;
    private readonly ILogger<DatabaseBackup> logger;

    public DatabaseBackup(AccountStore store, CloudOptions options, IHostEnvironment environment, ILogger<DatabaseBackup> logger)
    {
        this.store = store;
        directory = Path.Combine(Path.GetFullPath(options.DataDirectory, environment.ContentRootPath), "backups");
        keep = Math.Max(1, options.BackupsKept);
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var path = Back(DateTimeOffset.UtcNow);
                logger.LogInformation("Database backed up to {Path}.", path);
            }
            catch (Exception exception) when (exception is IOException || exception is Microsoft.Data.Sqlite.SqliteException
                || exception is UnauthorizedAccessException)
            {
                logger.LogError(exception, "The daily database backup failed.");
            }
            await Task.Delay(Interval, stoppingToken);
        }
    }

    public string Back(DateTimeOffset now)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "cloud-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".db");
        store.BackupTo(path);
        foreach (var old in Directory.GetFiles(directory, "cloud-*.db").OrderByDescending(file => file, StringComparer.Ordinal).Skip(keep))
        {
            File.Delete(old);
        }
        return path;
    }
}
