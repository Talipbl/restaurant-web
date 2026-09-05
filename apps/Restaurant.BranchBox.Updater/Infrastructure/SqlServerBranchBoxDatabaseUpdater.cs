using Microsoft.Data.SqlClient;

namespace Restaurant.BranchBox.Updater.Infrastructure;

public sealed class SqlServerBranchBoxDatabaseUpdater : IBranchBoxDatabaseUpdater
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    public SqlServerBranchBoxDatabaseUpdater(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
        {
            throw new InvalidOperationException("BranchBox bağlantı dizesinde Database/Initial Catalog zorunludur.");
        }

        _connectionString = builder.ConnectionString;
        _databaseName = builder.InitialCatalog;
    }

    public async Task EnsureQuiescentAsync(CancellationToken cancellationToken = default)
    {
        if (!await DatabaseExistsAsync(cancellationToken))
        {
            return;
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF OBJECT_ID(N'[dbo].[Shared_CashSessions]', N'U') IS NULL
                SELECT CAST(0 AS bigint);
            ELSE
                SELECT COUNT_BIG(*) FROM [dbo].[Shared_CashSessions] WHERE [Status] = 1;
            """;

        var openSessionCount = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
        if (openSessionCount > 0)
        {
            throw new InvalidOperationException(
                $"Güncelleme reddedildi: {openSessionCount} açık kasa oturumu var.");
        }
    }

    public async Task<string?> GetCurrentSchemaVersionAsync(CancellationToken cancellationToken = default)
    {
        if (!await DatabaseExistsAsync(cancellationToken))
        {
            return null;
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NULL
                SELECT CAST(NULL AS nvarchar(150));
            ELSE
                SELECT MAX([MigrationId]) FROM [dbo].[__EFMigrationsHistory];
            """;
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    public async Task BackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        backupPath = Path.GetFullPath(backupPath);
        Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);

        await using var connection = new SqlConnection(CreateMasterConnectionString());
        await connection.OpenAsync(cancellationToken);
        await ExecuteBackupCommandAsync(
            connection,
            $"BACKUP DATABASE {QuoteIdentifier(_databaseName)} TO DISK = @path WITH INIT, CHECKSUM;",
            backupPath,
            cancellationToken);
        await ExecuteBackupCommandAsync(
            connection,
            "RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM;",
            backupPath,
            cancellationToken);
    }

    public async Task RestoreAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        backupPath = Path.GetFullPath(backupPath);
        if (!File.Exists(backupPath))
        {
            throw new FileNotFoundException("Rollback veritabanı yedeği bulunamadı.", backupPath);
        }

        await using var connection = new SqlConnection(CreateMasterConnectionString());
        await connection.OpenAsync(cancellationToken);
        var database = QuoteIdentifier(_databaseName);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandTimeout = 0;
            command.CommandText = $"""
                ALTER DATABASE {database} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                RESTORE DATABASE {database} FROM DISK = @path WITH REPLACE, CHECKSUM;
                ALTER DATABASE {database} SET MULTI_USER;
                """;
            command.Parameters.AddWithValue("@path", backupPath);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch
        {
            await using var recovery = connection.CreateCommand();
            recovery.CommandText = $"ALTER DATABASE {database} SET MULTI_USER;";
            await recovery.ExecuteNonQueryAsync(CancellationToken.None);
            throw;
        }
    }

    private string CreateMasterConnectionString()
    {
        var builder = new SqlConnectionStringBuilder(_connectionString)
        {
            InitialCatalog = "master"
        };
        return builder.ConnectionString;
    }

    private async Task<bool> DatabaseExistsAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(CreateMasterConnectionString());
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CASE WHEN DB_ID(@databaseName) IS NULL THEN 0 ELSE 1 END;";
        command.Parameters.AddWithValue("@databaseName", _databaseName);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken)) == 1;
    }

    private static async Task ExecuteBackupCommandAsync(
        SqlConnection connection,
        string sql,
        string backupPath,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 0;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@path", backupPath);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string QuoteIdentifier(string value)
    {
        return $"[{value.Replace("]", "]]", StringComparison.Ordinal)}]";
    }
}
