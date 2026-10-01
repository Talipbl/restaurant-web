using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Data.SqlClient;
using Restaurant.BranchBox.Updater.Infrastructure;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Updater.Tests;

/// <summary>
/// Kurulumun SQL hazırlığı. Gerçek SQL Server'a dokunan kısım (login/kullanıcı/rol) burada sınanmaz;
/// sınanan, sahada sessizce yanlış çalışacak olan kararlar: hangi kimlikle bağlanıldığı ve hangi
/// hesaplara yetki verildiği.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DatabaseProvisionerTests
{
    /// <summary>
    /// Uygulamanın SQL login'i veritabanı oluşturamayabilir; hazırlık kurulumu yapan yöneticinin Windows
    /// kimliğiyle yapılmalı ve uygulamanın parolası bağlantıya taşınmamalı.
    /// </summary>
    [Fact]
    public void Administrative_Connection_Should_Use_Windows_Identity_And_Drop_Sql_Credentials()
    {
        var provisioner = new SqlServerBranchBoxDatabaseProvisioner(
            "Server=.\\SQLEXPRESS;Database=RestaurantBranchBox;User Id=kutu;Password=gizli;TrustServerCertificate=true");

        var administrative = new SqlConnectionStringBuilder(
            provisioner.CreateAdministrativeConnectionString("master"));

        provisioner.UsesIntegratedSecurity.ShouldBeFalse();
        administrative.IntegratedSecurity.ShouldBeTrue();
        administrative.UserID.ShouldBeEmpty();
        administrative.Password.ShouldBeEmpty();
        administrative.DataSource.ShouldBe(".\\SQLEXPRESS");
        administrative.InitialCatalog.ShouldBe("master");
        administrative.TrustServerCertificate.ShouldBeTrue();
    }

    [Fact]
    public void Connection_String_Without_Database_Should_Be_Rejected()
    {
        Should.Throw<InvalidOperationException>(
            () => new SqlServerBranchBoxDatabaseProvisioner("Server=.;Trusted_Connection=True"));
    }

    /// <summary>
    /// Yetki, kutunun (LocalService) ve agent'ın (LocalSystem) GERÇEK hesaplarına verilmeli. Adlar
    /// SID'den çözülür: yerelleştirilmiş Windows'ta "NT AUTHORITY\LOCAL SERVICE" adı çözülmeyebilir.
    /// Yalnız agent dbcreator alır; var olan veritabanı üzerine RESTORE onu ister.
    /// </summary>
    [Fact]
    public void Service_Principals_Should_Be_LocalService_And_LocalSystem()
    {
        var principals = SqlServerBranchBoxDatabaseProvisioner.ServicePrincipals
            .ToDictionary(
                principal => ((SecurityIdentifier)new NTAccount(principal.LoginName).Translate(typeof(SecurityIdentifier))).Value,
                principal => principal.GrantDbCreator);

        principals.Count.ShouldBe(2);
        principals["S-1-5-19"].ShouldBeFalse();
        principals["S-1-5-18"].ShouldBeTrue();
    }

    /// <summary>LocalSystem zaten her yere yazar; ona ayrıca izin eklenmez.</summary>
    [Theory]
    [InlineData("LocalSystem")]
    [InlineData("NT AUTHORITY\\SYSTEM")]
    [InlineData("")]
    [InlineData(null)]
    public void Backup_Access_Should_Not_Be_Granted_To_LocalSystem(string? serviceAccount)
    {
        SqlServerBranchBoxDatabaseProvisioner.ResolveServiceIdentity(serviceAccount).ShouldBeNull();
    }

    [Fact]
    public void Backup_Access_Should_Resolve_Other_Service_Accounts()
    {
        var identity = SqlServerBranchBoxDatabaseProvisioner.ResolveServiceIdentity("NT AUTHORITY\\NETWORK SERVICE");

        identity.ShouldNotBeNull();
        identity!.Value.ShouldBe("S-1-5-20");
    }
}
