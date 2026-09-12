using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Identity;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

public sealed class BranchBoxIdentityStore_Tests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "restaurant-branchbox-identity-tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Identity_Should_Be_Encrypted_And_Readable_After_Reopen()
    {
        const string credential = "sentinel-credential-REST-317";
        var identity = CreateIdentity(credential);
        var paths = CreatePaths();
        var provider = DataProtectionProvider.Create(
            new DirectoryInfo(paths.DataProtectionKeysPath),
            builder => builder.SetApplicationName("Restaurant.BranchBox.Tests"));

        var firstStore = new FileBranchBoxIdentityStore(paths, provider);
        await firstStore.SaveAsync(identity);

        var serialized = await File.ReadAllTextAsync(paths.IdentityPath);
        serialized.ShouldNotContain(credential);

        var reopenedStore = new FileBranchBoxIdentityStore(paths, provider);
        var restored = await reopenedStore.ReadAsync();

        restored.ShouldNotBeNull();
        restored!.BoxId.ShouldBe(identity.BoxId);
        restored.Credential.ShouldBe(credential);
    }

    [Fact]
    public async Task Revoke_Should_Survive_Reopen()
    {
        var paths = CreatePaths();
        var provider = DataProtectionProvider.Create(new DirectoryInfo(paths.DataProtectionKeysPath));
        var store = new FileBranchBoxIdentityStore(paths, provider);
        var revokedAt = new DateTime(2026, 9, 5, 12, 0, 0, DateTimeKind.Utc);

        await store.SaveAsync(CreateIdentity("credential"));
        await store.MarkRevokedAsync(revokedAt);

        var restored = await new FileBranchBoxIdentityStore(paths, provider).ReadAsync();
        restored!.IsRevoked.ShouldBeTrue();
        restored.RevokedAt.ShouldBe(revokedAt);
    }

    /// <summary>
    /// bkz. REST-320 - <b>regresyon.</b> Aktivasyon bekleme bayrağı dosyada saklanmıyordu; her
    /// okuma <c>false</c> dönüyordu. Görünür iki sonucu vardı: kurulum ekranı hiç açılmıyor
    /// (satış ekranı aktarım bitmeden geliyor) ve <c>BootstrapOrchestrator</c> aktarımı hiç
    /// başlatmıyordu — kutu sonsuza dek "aktivasyon bekliyorum ama indirmiyorum" hâlinde
    /// kalıyordu. Hata sessizdi: yazma başarıyla dönüyor, değer sessizce düşüyordu.
    /// </summary>
    [Fact]
    public async Task Activation_Pending_Should_Survive_Reopen()
    {
        var paths = CreatePaths();
        var provider = DataProtectionProvider.Create(new DirectoryInfo(paths.DataProtectionKeysPath));
        var store = new FileBranchBoxIdentityStore(paths, provider);

        await store.SaveAsync(CreateIdentity("credential", activationPending: true));

        var restored = await new FileBranchBoxIdentityStore(paths, provider).ReadAsync();
        restored!.ActivationPending.ShouldBeTrue();

        // Aktivasyon geldiğinde bayrak kapanır ve bu da kalıcıdır.
        await store.SaveAsync(CreateIdentity("credential", activationPending: false));
        (await new FileBranchBoxIdentityStore(paths, provider).ReadAsync())!
            .ActivationPending.ShouldBeFalse();
    }

    [Fact]
    public async Task Corrupt_Identity_Should_Return_Explicit_Identity_Error()
    {
        var paths = CreatePaths();
        Directory.CreateDirectory(paths.IdentityDirectory);
        await File.WriteAllTextAsync(paths.IdentityPath, "{yarim-json");
        var provider = new EphemeralDataProtectionProvider();
        var store = new FileBranchBoxIdentityStore(paths, provider);

        await Should.ThrowAsync<BranchBoxIdentityException>(() => store.ReadAsync());
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private BranchBoxPaths CreatePaths()
    {
        return new BranchBoxPaths(Options.Create(new BranchBoxCloudAgentOptions
        {
            IdentityDirectory = _directory
        }));
    }

    private static BranchBoxIdentity CreateIdentity(
        string credential,
        bool activationPending = false) => new()
    {
        BoxId = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        OrganizationUnitId = Guid.NewGuid(),
        Credential = credential,
        ProvisionedAt = new DateTime(2026, 9, 5, 10, 0, 0, DateTimeKind.Utc),
        ActivationPending = activationPending
    };
}
