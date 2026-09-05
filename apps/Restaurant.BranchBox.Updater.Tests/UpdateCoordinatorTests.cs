using System.Security.Cryptography;
using Restaurant.BranchBox.Updater.Packages;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Updater.Tests;

public sealed class UpdateCoordinatorTests
{
    [Fact]
    public async Task Aktif_Surum_Pointeri_Atomik_Olarak_Okunup_Yazilmali()
    {
        var root = Path.Combine(Path.GetTempPath(), "branchbox-pointer-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new ActiveReleaseStore(Path.Combine(root, "active-release.json"));
            await store.ActivateAsync("2.0.0");

            (await store.GetActiveVersionAsync()).ShouldBe("2.0.0");
            File.Exists(Path.Combine(root, "active-release.json.tmp")).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Gecersiz_Paket_Servisi_Durdurmamali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Verifier.Error = new CryptographicException("geçersiz imza");

        await Should.ThrowAsync<CryptographicException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Service.StopCount.ShouldBe(0);
        fixture.Database.BackupCount.ShouldBe(0);
    }

    [Fact]
    public async Task Health_Hatasinda_Surum_ve_Veritabani_Geri_Alinmali()
    {
        var fixture = new CoordinatorFixture { HealthResult = false };

        await Should.ThrowAsync<InvalidOperationException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Active.ActivatedVersions.ShouldBe(["2.0.0", "1.0.0"]);
        fixture.Database.RestoreCount.ShouldBe(1);
        fixture.Service.StartCount.ShouldBe(2);
        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.RolledBack);
    }

    /// <summary>
    /// Açık kasa varken güncelleme reddedilir ve bu, şubenin satışını HİÇ kesmeden olur.
    /// Kontrolü servis durdurulduktan sonraya bırakmak, zaten reddedilecek bir güncelleme uğruna
    /// kasiyeri düşürmek demekti.
    /// </summary>
    [Fact]
    public async Task Acik_Kasa_Varken_Servis_Hic_Durdurulmamali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Database.QuiescenceError = new InvalidOperationException("açık kasa");

        await Should.ThrowAsync<InvalidOperationException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Service.StopCount.ShouldBe(0);
        fixture.Service.StartCount.ShouldBe(0);
        fixture.Migrator.CallCount.ShouldBe(0);
        fixture.Database.BackupCount.ShouldBe(0);
        fixture.Active.ActivatedVersions.ShouldBeEmpty();
        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.Failed);
    }

    /// <summary>
    /// Ön kontrolle servisin durması arasında kasiyer yeni bir oturum açabilir. O aralıkta
    /// yakalanan açık kasa, migration'ı başlatmadan durdurmalı ve eski sürümü geri açmalıdır.
    /// </summary>
    [Fact]
    public async Task Durdurmadan_Sonra_Acilan_Kasa_Migrationi_Baslatmamali_ve_Eski_Surum_Acilmali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Database.QuiescenceError = new InvalidOperationException("açık kasa");
        fixture.Database.QuiescenceErrorOnCall = 2;

        await Should.ThrowAsync<InvalidOperationException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Database.QuiescenceCallCount.ShouldBe(2);
        fixture.Migrator.CallCount.ShouldBe(0);
        fixture.Database.BackupCount.ShouldBe(0);
        fixture.Active.ActivatedVersions.ShouldBe(["1.0.0"]);
        fixture.Service.StartCount.ShouldBe(1);
        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.RolledBack);
    }

    /// <summary>Sorunsuz güncellemede kontrol iki kez yapılır: durdurmadan önce ve durduktan sonra.</summary>
    [Fact]
    public async Task Basarili_Guncellemede_Kasa_Kontrolu_Durdurmanin_Iki_Yaninda_Yapilmali()
    {
        var fixture = new CoordinatorFixture();

        var result = await fixture.CreateCoordinator().ApplyAsync("package.zip");

        result.Phase.ShouldBe(UpdatePhase.Healthy);
        fixture.Database.QuiescenceCallCount.ShouldBe(2);
    }

    [Fact]
    public async Task BackedUp_Durumundan_Tekrar_Giris_Yedegi_Tekrarlamamali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Journal.State = new BranchBoxUpdateState
        {
            PackagePath = Path.GetFullPath("package.zip"),
            TargetVersion = "2.0.0",
            PreviousVersion = "1.0.0",
            PreviousSchemaVersion = "schema-1",
            ReleasePath = fixture.ReleasePath,
            BackupPath = "backup.bak",
            Phase = UpdatePhase.BackedUp
        };

        var result = await fixture.CreateCoordinator().ApplyAsync("package.zip");

        result.Phase.ShouldBe(UpdatePhase.Healthy);
        fixture.Database.BackupCount.ShouldBe(0);
        fixture.Migrator.CallCount.ShouldBe(1);
    }

    [Fact]
    public async Task Iptal_Edilen_Migration_Rollbacki_Iptal_Etmemeli()
    {
        var fixture = new CoordinatorFixture();
        fixture.Migrator.Error = new OperationCanceledException("migration iptal edildi");

        await Should.ThrowAsync<OperationCanceledException>(() =>
            fixture.CreateCoordinator().ApplyAsync("package.zip", new CancellationToken(canceled: true)));

        fixture.Database.RestoreCount.ShouldBe(1);
        fixture.Active.ActivatedVersions.ShouldBe(["1.0.0"]);
        fixture.Service.StartCount.ShouldBe(1);
        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.RolledBack);
    }

    [Fact]
    public async Task Basarisiz_Yedek_Eksik_Dosyayi_Geri_Yuklememeli_ve_Eski_Surumu_Baslatmali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Database.BackupError = new IOException("yedek yarım kaldı");

        await Should.ThrowAsync<IOException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Database.RestoreCount.ShouldBe(0);
        fixture.Active.ActivatedVersions.ShouldBe(["1.0.0"]);
        fixture.Service.StartCount.ShouldBe(1);
        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.RolledBack);
    }

    private sealed class CoordinatorFixture
    {
        public CoordinatorFixture()
        {
            ReleasePath = Path.GetFullPath("release-2");
            Manifest = new BranchBoxPackageManifest
            {
                PackageId = "restaurant-branchbox",
                Version = "2.0.0",
                RuntimeIdentifier = "test-runtime",
                MinimumCurrentVersion = "1.0.0",
                MaximumCurrentVersion = "1.9.9",
                TargetSchemaVersion = "schema-2",
                RollbackSchemaVersions = ["schema-1"],
                PayloadSha256 = new string('0', 64),
                PublishedAtUtc = DateTimeOffset.UtcNow,
                SigningKeyId = "test"
            };
            Verifier.Package = new VerifiedBranchBoxPackage(Path.GetFullPath("package.zip"), Manifest, []);
            Stager.ReleasePath = ReleasePath;
            Active.CurrentVersion = "1.0.0";
            Database.SchemaVersion = "schema-1";
        }

        public BranchBoxPackageManifest Manifest { get; }

        public string ReleasePath { get; }

        public FakeVerifier Verifier { get; } = new();

        public FakeStager Stager { get; } = new();

        public FakeJournal Journal { get; } = new();

        public FakeService Service { get; } = new();

        public FakeDatabase Database { get; } = new();

        public FakeMigrator Migrator { get; } = new();

        public FakeActiveRelease Active { get; } = new();

        public bool HealthResult { get; set; } = true;

        public BranchBoxUpdateCoordinator CreateCoordinator()
        {
            return new BranchBoxUpdateCoordinator(
                new BranchBoxUpdateOptions
                {
                    RootPath = Path.GetFullPath("test-root"),
                    SigningKeysPath = "unused",
                    ConnectionString = "unused",
                    RuntimeIdentifier = "test-runtime"
                },
                Verifier,
                Stager,
                Journal,
                Service,
                Database,
                Migrator,
                Active,
                new FakeHealth(() => HealthResult));
        }
    }

    private sealed class FakeVerifier : IBranchBoxPackageVerifier
    {
        public VerifiedBranchBoxPackage Package { get; set; } = null!;
        public Exception? Error { get; set; }

        public Task<VerifiedBranchBoxPackage> VerifyAsync(string packagePath, CancellationToken cancellationToken = default)
        {
            return Error is null ? Task.FromResult(Package) : Task.FromException<VerifiedBranchBoxPackage>(Error);
        }
    }

    private sealed class FakeStager : IReleaseStager
    {
        public string ReleasePath { get; set; } = null!;

        public Task<string> StageAsync(VerifiedBranchBoxPackage package, CancellationToken cancellationToken = default)
            => Task.FromResult(ReleasePath);
    }

    private sealed class FakeJournal : IUpdateJournal
    {
        public BranchBoxUpdateState? State { get; set; }

        public Task<BranchBoxUpdateState?> LoadAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(State);

        public Task SaveAsync(BranchBoxUpdateState state, CancellationToken cancellationToken = default)
        {
            State = state;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeService : IBranchBoxServiceController
    {
        public int StopCount { get; private set; }
        public int StartCount { get; private set; }

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            StartCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDatabase : IBranchBoxDatabaseUpdater
    {
        public string? SchemaVersion { get; set; }
        public Exception? QuiescenceError { get; set; }

        /// <summary>Kaçıncı kasa kontrolünün patlayacağı: 1 = servis durdurulmadan önceki ön kontrol, 2 = durduktan sonraki kesin kontrol.</summary>
        public int QuiescenceErrorOnCall { get; set; } = 1;

        public int QuiescenceCallCount { get; private set; }
        public Exception? BackupError { get; set; }
        public int BackupCount { get; private set; }
        public int RestoreCount { get; private set; }

        public Task EnsureQuiescentAsync(CancellationToken cancellationToken = default)
        {
            QuiescenceCallCount++;
            return QuiescenceError is not null && QuiescenceCallCount == QuiescenceErrorOnCall
                ? Task.FromException(QuiescenceError)
                : Task.CompletedTask;
        }

        public Task<string?> GetCurrentSchemaVersionAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(SchemaVersion);

        public Task BackupAsync(string backupPath, CancellationToken cancellationToken = default)
        {
            BackupCount++;
            return BackupError is null ? Task.CompletedTask : Task.FromException(BackupError);
        }

        public Task RestoreAsync(string backupPath, CancellationToken cancellationToken = default)
        {
            RestoreCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMigrator : IBranchBoxMigrationRunner
    {
        public int CallCount { get; private set; }
        public Exception? Error { get; set; }

        public Task MigrateAsync(string releasePath, string expectedSchemaVersion, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Error is null ? Task.CompletedTask : Task.FromException(Error);
        }
    }

    private sealed class FakeActiveRelease : IActiveReleaseStore
    {
        public string? CurrentVersion { get; set; }
        public List<string> ActivatedVersions { get; } = [];

        public Task<string?> GetActiveVersionAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CurrentVersion);

        public Task ActivateAsync(string version, CancellationToken cancellationToken = default)
        {
            ActivatedVersions.Add(version);
            CurrentVersion = version;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeHealth(Func<bool> result) : IBranchBoxHealthProbe
    {
        public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(result());
    }
}
