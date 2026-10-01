using System.Security.Cryptography;
using Restaurant.BranchBox.Updater.Packages;
using Restaurant.Devices.Packaging;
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
        var fixture = new CoordinatorFixture();
        fixture.HealthResults.Enqueue(false);
        fixture.HealthResults.Enqueue(true);

        await Should.ThrowAsync<InvalidOperationException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Active.ActivatedVersions.ShouldBe(["2.0.0", "1.0.0"]);
        fixture.Database.RestoreCount.ShouldBe(1);
        fixture.Service.StartCount.ShouldBe(2);
        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.RolledBack);
    }

    [Fact]
    public async Task Rollback_Edilen_Surum_De_Sagliksizsa_Servis_Kapali_ve_Bakim_Kilidi_Aktif_Kalmali()
    {
        var fixture = new CoordinatorFixture();
        fixture.HealthResults.Enqueue(false);
        fixture.HealthResults.Enqueue(false);

        await Should.ThrowAsync<AggregateException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.Failed);
        fixture.Maintenance.IsActive.ShouldBeTrue();
        fixture.Service.StopCount.ShouldBe(3);
        fixture.Service.StartCount.ShouldBe(2);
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

    /// <summary>
    /// bkz. REST-331 Faz 3 - durdurmadan sonra yakalanan açık kasa eski sürümü geri açar ama
    /// hatanın TİPİ korunur: Program bunu "ertelendi" (çıkış 3) olarak bildirir, "geri alındı"
    /// (4) olarak değil. Aksi hâlde kasası açık her kutu dağıtım planını durdururdu.
    /// </summary>
    [Fact]
    public async Task Durdurmadan_Sonra_Acik_Kasa_Ertelemenin_Tipini_Korumali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Database.QuiescenceError = new BranchBoxNotQuiescentException(1);
        fixture.Database.QuiescenceErrorOnCall = 2;

        await Should.ThrowAsync<BranchBoxNotQuiescentException>(() => fixture.CreateCoordinator().ApplyAsync("package.zip"));

        fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.RolledBack);
        fixture.Active.ActivatedVersions.ShouldBe(["1.0.0"]);
    }

    /// <summary>Sorunsuz güncellemede kontrol iki kez yapılır: durdurmadan önce ve durduktan sonra.</summary>
    [Fact]
    public async Task Basarili_Guncellemede_Kasa_Kontrolu_Durdurmanin_Iki_Yaninda_Yapilmali()
    {
        var fixture = new CoordinatorFixture();

        var result = await fixture.CreateCoordinator().ApplyAsync("package.zip");

        result.Phase.ShouldBe(UpdatePhase.Healthy);
        fixture.Database.QuiescenceCallCount.ShouldBe(2);
        fixture.Maintenance.EnterCount.ShouldBe(1);
        fixture.Maintenance.ExitCount.ShouldBe(1);
        fixture.Maintenance.IsActive.ShouldBeFalse();
        fixture.Observer.Phases.ShouldBe([
            UpdatePhase.Verified,
            UpdatePhase.Staged,
            UpdatePhase.BackedUp,
            UpdatePhase.Migrated,
            UpdatePhase.Activated
        ]);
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

    [Fact]
    public async Task Migrated_Durumundan_Yeniden_Giris_Migrationi_Tekrarlamamali()
    {
        var fixture = new CoordinatorFixture();
        fixture.Journal.State = new BranchBoxUpdateState
        {
            PackagePath = Path.GetFullPath("package.zip"),
            TargetVersion = "2.0.0",
            TargetSchemaVersion = "schema-2",
            PreviousVersion = "1.0.0",
            PreviousSchemaVersion = "schema-1",
            ReleasePath = fixture.ReleasePath,
            BackupPath = "backup.bak",
            Phase = UpdatePhase.Migrated
        };

        var result = await fixture.CreateCoordinator().ApplyAsync("package.zip");

        result.Phase.ShouldBe(UpdatePhase.Healthy);
        fixture.Database.BackupCount.ShouldBe(0);
        fixture.Migrator.CallCount.ShouldBe(0);
        fixture.Active.ActivatedVersions.ShouldBe(["2.0.0"]);
        fixture.Maintenance.IsActive.ShouldBeFalse();
    }

    [Theory]
    [InlineData(UpdatePhase.Verified, 1, 1, 1, 1)]
    [InlineData(UpdatePhase.Staged, 0, 1, 1, 1)]
    [InlineData(UpdatePhase.BackedUp, 0, 0, 1, 1)]
    [InlineData(UpdatePhase.Migrated, 0, 0, 0, 1)]
    [InlineData(UpdatePhase.Activated, 0, 0, 0, 0)]
    public async Task Kalici_Fazdan_Yeniden_Giris_Tamamlanmamis_Adimdan_Devam_Etmeli(
        UpdatePhase phase,
        int expectedStageCount,
        int expectedBackupCount,
        int expectedMigrationCount,
        int expectedActivationCount)
    {
        var fixture = new CoordinatorFixture();
        fixture.Journal.State = new BranchBoxUpdateState
        {
            PackagePath = Path.GetFullPath("package.zip"),
            TargetVersion = "2.0.0",
            TargetSchemaVersion = "schema-2",
            PreviousVersion = phase >= UpdatePhase.BackedUp ? "1.0.0" : null,
            PreviousSchemaVersion = phase >= UpdatePhase.BackedUp ? "schema-1" : null,
            ReleasePath = phase >= UpdatePhase.Staged ? fixture.ReleasePath : null,
            BackupPath = phase >= UpdatePhase.BackedUp ? "backup.bak" : null,
            Phase = phase
        };
        if (phase >= UpdatePhase.Activated)
        {
            fixture.Active.CurrentVersion = "2.0.0";
        }

        var result = await fixture.CreateCoordinator().ApplyAsync("package.zip");

        result.Phase.ShouldBe(UpdatePhase.Healthy);
        fixture.Stager.CallCount.ShouldBe(expectedStageCount);
        fixture.Database.BackupCount.ShouldBe(expectedBackupCount);
        fixture.Migrator.CallCount.ShouldBe(expectedMigrationCount);
        fixture.Active.ActivatedVersions.Count.ShouldBe(expectedActivationCount);
        fixture.Maintenance.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Saglikli_Guncelleme_Bir_Onceki_Surume_Geri_Alinabilmeli()
    {
        var fixture = new CoordinatorFixture();
        fixture.PrepareHealthyUpdateForRollback();

        try
        {
            var result = await fixture.CreateCoordinator().RollbackAsync();

            result.Phase.ShouldBe(UpdatePhase.RolledBack);
            result.RollbackPhase.ShouldBe(RollbackPhase.Healthy);
            result.RolledBackAtUtc.ShouldNotBeNull();
            fixture.Database.RestoreCount.ShouldBe(1);
            fixture.Active.ActivatedVersions.ShouldBe(["1.0.0"]);
            fixture.Service.StopCount.ShouldBe(1);
            fixture.Service.StartCount.ShouldBe(1);
            fixture.Maintenance.IsActive.ShouldBeFalse();
        }
        finally
        {
            fixture.DeleteRoot();
        }
    }

    [Fact]
    public async Task Yarida_Kalan_Rollback_Veritabani_Geri_Yuklemesini_Tekrarlamamali()
    {
        var fixture = new CoordinatorFixture();
        fixture.PrepareHealthyUpdateForRollback(RollbackPhase.DatabaseRestored);

        try
        {
            var result = await fixture.CreateCoordinator().RollbackAsync();

            result.Phase.ShouldBe(UpdatePhase.RolledBack);
            fixture.Database.RestoreCount.ShouldBe(0);
            fixture.Active.ActivatedVersions.ShouldBe(["1.0.0"]);
        }
        finally
        {
            fixture.DeleteRoot();
        }
    }

    [Fact]
    public async Task Pointer_Degisip_Journal_Yazilamadan_Kesilen_Rollback_Guvenle_Devam_Etmeli()
    {
        var fixture = new CoordinatorFixture();
        fixture.PrepareHealthyUpdateForRollback(RollbackPhase.DatabaseRestored);
        fixture.Active.CurrentVersion = "1.0.0";

        try
        {
            var result = await fixture.CreateCoordinator().RollbackAsync();

            result.Phase.ShouldBe(UpdatePhase.RolledBack);
            fixture.Database.RestoreCount.ShouldBe(0);
            fixture.Active.ActivatedVersions.ShouldBeEmpty();
            fixture.Service.StartCount.ShouldBe(1);
        }
        finally
        {
            fixture.DeleteRoot();
        }
    }

    [Fact]
    public async Task Rollback_Health_Hatasinda_Bakim_Kilidi_Kalmali_ve_Servis_Durmali()
    {
        var fixture = new CoordinatorFixture { HealthResult = false };
        fixture.PrepareHealthyUpdateForRollback();

        try
        {
            await Should.ThrowAsync<InvalidOperationException>(() => fixture.CreateCoordinator().RollbackAsync());

            fixture.Journal.State!.Phase.ShouldBe(UpdatePhase.Healthy);
            fixture.Journal.State.RollbackPhase.ShouldBe(RollbackPhase.Activated);
            fixture.Journal.State.LastError.ShouldNotBeNullOrWhiteSpace();
            fixture.Maintenance.IsActive.ShouldBeTrue();
            fixture.Service.StopCount.ShouldBe(2);
        }
        finally
        {
            fixture.DeleteRoot();
        }
    }

    [Fact]
    public async Task Bakim_Kilidi_Diske_Atomik_Yazilmali_ve_Kaldirilabilmeli()
    {
        var root = Path.Combine(Path.GetTempPath(), "branchbox-maintenance-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "state", "update-maintenance.json");
        var guard = new FileUpdateMaintenanceGuard(path);

        try
        {
            await guard.EnterAsync(Guid.NewGuid(), "2.0.0");
            File.Exists(path).ShouldBeTrue();
            File.Exists(path + ".tmp").ShouldBeFalse();

            await guard.ExitAsync();
            File.Exists(path).ShouldBeFalse();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Tatbikat_Gozlemcisi_Hedef_Fazdan_Sonra_Hazirlik_Isareti_Yazmali()
    {
        var root = Path.Combine(Path.GetTempPath(), "branchbox-phase-pause-" + Guid.NewGuid().ToString("N"));
        using var cancellation = new CancellationTokenSource();
        var observer = new FileUpdatePhasePause(UpdatePhase.Migrated, root);

        try
        {
            await observer.OnPersistedAsync(UpdatePhase.BackedUp);
            Directory.Exists(root).ShouldBeFalse();

            var pause = observer.OnPersistedAsync(UpdatePhase.Migrated, cancellation.Token);
            var readyPath = Path.Combine(root, "drill-ready-Migrated.json");
            await WaitUntilAsync(() => File.Exists(readyPath));
            cancellation.Cancel();
            await Should.ThrowAsync<OperationCanceledException>(() => pause);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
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

        public string RootPath { get; private set; } = Path.GetFullPath("test-root");

        public FakeVerifier Verifier { get; } = new();

        public FakeStager Stager { get; } = new();

        public FakeJournal Journal { get; } = new();

        public FakeService Service { get; } = new();

        public FakeDatabase Database { get; } = new();

        public FakeMigrator Migrator { get; } = new();

        public FakeActiveRelease Active { get; } = new();

        public FakeMaintenanceGuard Maintenance { get; } = new();

        public FakePhaseObserver Observer { get; } = new();

        public bool HealthResult { get; set; } = true;

        public Queue<bool> HealthResults { get; } = new();

        public void PrepareHealthyUpdateForRollback(RollbackPhase rollbackPhase = RollbackPhase.None)
        {
            RootPath = Path.Combine(Path.GetTempPath(), "branchbox-rollback-test-" + Guid.NewGuid().ToString("N"));
            var previousReleasePath = Path.Combine(RootPath, "releases", "1.0.0");
            Directory.CreateDirectory(previousReleasePath);
            File.WriteAllBytes(Path.Combine(previousReleasePath, "Restaurant.BranchBox.exe"), []);
            Active.CurrentVersion = "2.0.0";
            Journal.State = new BranchBoxUpdateState
            {
                PackagePath = Path.GetFullPath("package.zip"),
                TargetVersion = "2.0.0",
                TargetSchemaVersion = "schema-2",
                PreviousVersion = "1.0.0",
                PreviousSchemaVersion = "schema-1",
                ReleasePath = ReleasePath,
                BackupPath = Path.Combine(RootPath, "backups", "update.bak"),
                Phase = UpdatePhase.Healthy,
                RollbackPhase = rollbackPhase
            };
        }

        public void DeleteRoot()
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }

        public BranchBoxUpdateCoordinator CreateCoordinator()
        {
            return new BranchBoxUpdateCoordinator(
                new BranchBoxUpdateOptions
                {
                    RootPath = RootPath,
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
                new FakeHealth(() => HealthResults.Count > 0 ? HealthResults.Dequeue() : HealthResult),
                Maintenance,
                Observer);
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

        public int CallCount { get; private set; }

        public Task<string> StageAsync(VerifiedBranchBoxPackage package, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(ReleasePath);
        }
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

    private sealed class FakeMaintenanceGuard : IUpdateMaintenanceGuard
    {
        public int EnterCount { get; private set; }
        public int ExitCount { get; private set; }
        public bool IsActive { get; private set; }

        public Task EnterAsync(Guid operationId, string targetVersion, CancellationToken cancellationToken = default)
        {
            EnterCount++;
            IsActive = true;
            return Task.CompletedTask;
        }

        public Task ExitAsync(CancellationToken cancellationToken = default)
        {
            ExitCount++;
            IsActive = false;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePhaseObserver : IUpdatePhaseObserver
    {
        public List<UpdatePhase> Phases { get; } = [];

        public Task OnPersistedAsync(UpdatePhase phase, CancellationToken cancellationToken = default)
        {
            Phases.Add(phase);
            return Task.CompletedTask;
        }
    }
}
