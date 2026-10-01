using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Data.SqlClient;

namespace Restaurant.BranchBox.Updater.Infrastructure;

/// <summary>
/// Kurulumun SQL Server tarafı: veritabanı, servis hesaplarının login/kullanıcıları ve yedek dizini izni.
///
/// <para>
/// Kutu uygulaması <c>LocalService</c>, güncellemeyi yürüten agent (dolayısıyla updater) <c>LocalSystem</c>
/// olarak bağlanır; ikisinin de SQL Server'da varsayılan bir login'i YOKTUR. İlk kurulumda şemayı kuran
/// updater yöneticinin hesabıyla koştuğu için bu fark geliştirme makinesinde hiç görünmez: sahada servis
/// açılışta "Login failed" alır, health geçmez ve kurulum geri alınır.
/// </para>
/// <para>
/// Yetkiler: kutu <c>db_owner</c> (başlangıç paketi <c>IDENTITY_INSERT</c>, boş veritabanında açılış
/// migration'ı); agent <c>db_owner</c> + <c>dbcreator</c> (var olan veritabanı üzerine <c>RESTORE</c>
/// dbcreator ya da sahiplik ister, veritabanının sahibi ise kurulumu yapan yöneticidir).
/// </para>
/// <para>İdempotenttir; her kurulumda yeniden çalıştırılır.</para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SqlServerBranchBoxDatabaseProvisioner
{
    private readonly SqlConnectionStringBuilder _application;

    public SqlServerBranchBoxDatabaseProvisioner(string connectionString)
    {
        _application = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(_application.InitialCatalog))
        {
            throw new InvalidOperationException("BranchBox bağlantı dizesinde Database/Initial Catalog zorunludur.");
        }
    }

    public string DatabaseName => _application.InitialCatalog;

    /// <summary>Uygulama Windows kimliğiyle mi bağlanıyor; değilse login'ler kurulumun işi değildir.</summary>
    public bool UsesIntegratedSecurity => _application.IntegratedSecurity;

    /// <summary>Kutu servisi ve agent; adlar SID'den çözülür (yerelleştirilmiş Windows'ta İngilizce ad tutmaz).</summary>
    public static IReadOnlyList<BranchBoxSqlPrincipal> ServicePrincipals { get; } =
    [
        new(TranslateWellKnown(WellKnownSidType.LocalServiceSid), GrantDbCreator: false),
        new(TranslateWellKnown(WellKnownSidType.LocalSystemSid), GrantDbCreator: true)
    ];

    public async Task ProvisionAsync(TextWriter log, CancellationToken cancellationToken = default)
    {
        // Kurulumu yapan yöneticinin kimliğiyle bağlanılır; uygulamanın SQL login'i (varsa) veritabanı
        // oluşturma yetkisine sahip olmak zorunda değildir.
        await using (var master = new SqlConnection(CreateAdministrativeConnectionString("master")))
        {
            await master.OpenAsync(cancellationToken);
            await ExecuteAsync(master, CreateDatabaseSql, cancellationToken, ("@database", DatabaseName));
            log.WriteLine($"Veritabanı hazır: {DatabaseName}");

            if (!UsesIntegratedSecurity)
            {
                log.WriteLine(
                    "Bağlantı dizesi SQL kimlik doğrulaması kullanıyor; o login'in bu veritabanında db_owner " +
                    "olması kurulumu yapanın sorumluluğundadır. Windows servis hesaplarına login açılmadı.");
                return;
            }

            foreach (var principal in ServicePrincipals)
            {
                await ExecuteAsync(master, CreateLoginSql, cancellationToken, ("@login", principal.LoginName));
                if (principal.GrantDbCreator)
                {
                    await ExecuteAsync(master, GrantDbCreatorSql, cancellationToken, ("@login", principal.LoginName));
                }
            }
        }

        await using var database = new SqlConnection(CreateAdministrativeConnectionString(DatabaseName));
        await database.OpenAsync(cancellationToken);
        foreach (var principal in ServicePrincipals)
        {
            await ExecuteAsync(database, GrantDbOwnerSql, cancellationToken, ("@login", principal.LoginName));
            log.WriteLine($"SQL yetkisi verildi: {principal.LoginName} (db_owner{(principal.GrantDbCreator ? ", dbcreator" : "")})");
        }
    }

    /// <summary>
    /// <c>BACKUP DATABASE</c> dosyayı SQL Server SÜRECİ yazar, updater değil. Dizine o hesabın yazma izni
    /// yoksa kurulumdan sonraki İLK güncelleme yedek adımında düşer ve her seferinde geri alınır.
    /// Hesap SQL Server'ın kendisinden okunur; sunucu bu makinede değilse yapılacak bir şey yoktur.
    /// </summary>
    public async Task GrantBackupDirectoryAccessAsync(
        string backupsPath,
        TextWriter log,
        CancellationToken cancellationToken = default)
    {
        await using var master = new SqlConnection(CreateAdministrativeConnectionString("master"));
        await master.OpenAsync(cancellationToken);

        await using var command = master.CreateCommand();
        command.CommandText = ServiceAccountSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            log.WriteLine("SQL Server servis hesabı okunamadı; yedek dizini izni elle verilmeli.");
            return;
        }

        var machineName = reader.GetString(0);
        var serviceAccount = reader.IsDBNull(1) ? null : reader.GetString(1);
        if (!string.Equals(machineName, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
        {
            log.WriteLine($"SQL Server başka bir makinede ({machineName}); yedek dizini izni o makinede verilmeli.");
            return;
        }

        var identity = ResolveServiceIdentity(serviceAccount);
        if (identity is null)
        {
            log.WriteLine($"SQL Server servis hesabı ({serviceAccount ?? "<boş>"}) için ek izin gerekmiyor.");
            return;
        }

        var directory = new DirectoryInfo(Path.GetFullPath(backupsPath));
        directory.Create();
        var acl = directory.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(
            identity,
            FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        directory.SetAccessControl(acl);
        log.WriteLine($"Yedek dizini izni verildi: {serviceAccount} → {directory.FullName}");
    }

    /// <summary>
    /// SQL Server'ın bildirdiği servis hesabını ACL kimliğine çevirir. LocalSystem zaten her yere yazar;
    /// sanal hesap (<c>NT Service\MSSQL$SQLEXPRESS</c>) ve diğer hesaplar adla çözülür.
    /// </summary>
    public static IdentityReference? ResolveServiceIdentity(string? serviceAccount)
    {
        if (string.IsNullOrWhiteSpace(serviceAccount)
            || string.Equals(serviceAccount, "LocalSystem", StringComparison.OrdinalIgnoreCase)
            || string.Equals(serviceAccount, @"NT AUTHORITY\SYSTEM", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = serviceAccount.StartsWith(@".\", StringComparison.Ordinal)
            ? Environment.MachineName + serviceAccount[1..]
            : serviceAccount;
        return new NTAccount(name).Translate(typeof(SecurityIdentifier));
    }

    public string CreateAdministrativeConnectionString(string initialCatalog)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = _application.DataSource,
            InitialCatalog = initialCatalog,
            IntegratedSecurity = true,
            TrustServerCertificate = _application.TrustServerCertificate,
            Encrypt = _application.Encrypt,
            ConnectTimeout = _application.ConnectTimeout
        };
        return builder.ConnectionString;
    }

    private static string TranslateWellKnown(WellKnownSidType type) =>
        new SecurityIdentifier(type, domainSid: null).Translate(typeof(NTAccount)).Value;

    private static async Task ExecuteAsync(
        SqlConnection connection,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, string Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(name, System.Data.SqlDbType.NVarChar, 128).Value = value;
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Ad parametre olarak gelir ve yalnız QUOTENAME ile metne girer; dinamik SQL'e ham ad eklenmez.
    internal const string CreateDatabaseSql = """
        IF DB_ID(@database) IS NULL
        BEGIN
            DECLARE @sql nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(@database) + N';';
            EXEC sys.sp_executesql @sql;
        END
        """;

    internal const string CreateLoginSql = """
        IF SUSER_ID(@login) IS NULL
        BEGIN
            DECLARE @sql nvarchar(max) = N'CREATE LOGIN ' + QUOTENAME(@login) + N' FROM WINDOWS;';
            EXEC sys.sp_executesql @sql;
        END
        """;

    // Zaten üye olan login için ADD MEMBER hata vermez.
    internal const string GrantDbCreatorSql = """
        DECLARE @sql nvarchar(max) = N'ALTER SERVER ROLE [dbcreator] ADD MEMBER ' + QUOTENAME(@login) + N';';
        EXEC sys.sp_executesql @sql;
        """;

    // sysadmin üyesi login her veritabanında dbo'ya eşlenir; ona kullanıcı açmak hata verir. Login başka
    // bir adla zaten eşlenmişse (ör. veritabanının sahibi) o kullanıcı kullanılır.
    internal const string GrantDbOwnerSql = """
        IF IS_SRVROLEMEMBER(N'sysadmin', @login) = 1
            RETURN;

        DECLARE @sid varbinary(85) = SUSER_SID(@login);
        DECLARE @sql nvarchar(max);
        IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE [sid] = @sid)
        BEGIN
            SET @sql = N'CREATE USER ' + QUOTENAME(@login) + N' FOR LOGIN ' + QUOTENAME(@login) + N';';
            EXEC sys.sp_executesql @sql;
        END

        DECLARE @user sysname = (SELECT [name] FROM sys.database_principals WHERE [sid] = @sid);
        IF @user <> N'dbo' AND IS_ROLEMEMBER(N'db_owner', @user) = 0
        BEGIN
            SET @sql = N'ALTER ROLE [db_owner] ADD MEMBER ' + QUOTENAME(@user) + N';';
            EXEC sys.sp_executesql @sql;
        END
        """;

    private const string ServiceAccountSql = """
        SELECT CAST(SERVERPROPERTY('ComputerNamePhysicalNetBIOS') AS nvarchar(128)),
               (SELECT TOP (1) service_account
                FROM sys.dm_server_services
                WHERE servicename LIKE N'SQL Server (%')
        """;
}

public sealed record BranchBoxSqlPrincipal(string LoginName, bool GrantDbCreator);
