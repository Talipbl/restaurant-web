using Restaurant.BranchBox.Updater.Packages;

namespace Restaurant.BranchBox.Updater;

public sealed class BranchBoxUpdateCoordinator
{
    private readonly BranchBoxUpdateOptions _options;
    private readonly IBranchBoxPackageVerifier _packageVerifier;
    private readonly IReleaseStager _releaseStager;
    private readonly IUpdateJournal _journal;
    private readonly IBranchBoxServiceController _serviceController;
    private readonly IBranchBoxDatabaseUpdater _database;
    private readonly IBranchBoxMigrationRunner _migrationRunner;
    private readonly IActiveReleaseStore _activeReleaseStore;
    private readonly IBranchBoxHealthProbe _healthProbe;

    public BranchBoxUpdateCoordinator(
        BranchBoxUpdateOptions options,
        IBranchBoxPackageVerifier packageVerifier,
        IReleaseStager releaseStager,
        IUpdateJournal journal,
        IBranchBoxServiceController serviceController,
        IBranchBoxDatabaseUpdater database,
        IBranchBoxMigrationRunner migrationRunner,
        IActiveReleaseStore activeReleaseStore,
        IBranchBoxHealthProbe healthProbe)
    {
        _options = options;
        _packageVerifier = packageVerifier;
        _releaseStager = releaseStager;
        _journal = journal;
        _serviceController = serviceController;
        _database = database;
        _migrationRunner = migrationRunner;
        _activeReleaseStore = activeReleaseStore;
        _healthProbe = healthProbe;
    }

    public async Task<BranchBoxUpdateState> ApplyAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        packagePath = Path.GetFullPath(packagePath);

        // Her yeniden girişte imza tekrar doğrulanır. Journal "Verified" dese bile diskteki paket
        // sonradan değiştirilmiş olabilir; servis güvenilmeyen byte'lar için durdurulmaz.
        var package = await _packageVerifier.VerifyAsync(packagePath, cancellationToken);
        if (!string.Equals(package.Manifest.PackageId, "restaurant-branchbox", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Yanlış paket kimliği: {package.Manifest.PackageId}.");
        }

        if (!string.Equals(
                package.Manifest.RuntimeIdentifier,
                _options.RuntimeIdentifier,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Paket runtime'ı bu kutuyla uyumlu değil: {package.Manifest.RuntimeIdentifier} / {_options.RuntimeIdentifier}.");
        }

        var state = await GetOrCreateStateAsync(package, cancellationToken);
        if (state.Phase == UpdatePhase.Healthy)
        {
            return state;
        }

        var serviceStopped = false;
        var maintenanceStarted = false;
        try
        {
            if (state.Phase < UpdatePhase.Verified)
            {
                state.Phase = UpdatePhase.Verified;
                await _journal.SaveAsync(state, cancellationToken);
            }

            if (state.Phase < UpdatePhase.Staged)
            {
                state.ReleasePath = await _releaseStager.StageAsync(package, cancellationToken);
                state.Phase = UpdatePhase.Staged;
                await _journal.SaveAsync(state, cancellationToken);
            }

            if (string.IsNullOrWhiteSpace(state.ReleasePath))
            {
                throw new InvalidDataException("Update journal release yolunu içermiyor.");
            }

            state.PreviousVersion ??= await _activeReleaseStore.GetActiveVersionAsync(cancellationToken);
            package.Manifest.EnsureCanUpgradeFrom(state.PreviousVersion);

            state.PreviousSchemaVersion ??= await _database.GetCurrentSchemaVersionAsync(cancellationToken);
            EnsureRollbackIsSupported(package.Manifest, state);
            await _journal.SaveAsync(state, cancellationToken);

            // Açık kasa kontrolü servis DURDURULMADAN önce yapılır. Gerekçe, imzasız paket için
            // servisin durdurulmamasıyla aynıdır: zaten reddedilecek bir güncelleme uğruna şubenin
            // satışını düşürmek, kasiyere yapılmış gereksiz bir kesintidir. Kontrol için servisin
            // durması gerekmiyor - açık oturum sayısı canlı veritabanından okunuyor.
            await _database.EnsureQuiescentAsync(cancellationToken);

            maintenanceStarted = true;
            await _serviceController.StopAsync(cancellationToken);
            serviceStopped = true;

            // Ön kontrolle durdurma arasında kasiyer yeni bir oturum açmış olabilir; kararı
            // yalnızca ön kontrole dayandırmak, açık kasanın üstünde migration çalıştırmak
            // demek olurdu. Kesin kontrol, kimsenin artık yazamayacağı noktada tekrarlanır.
            await _database.EnsureQuiescentAsync(cancellationToken);

            if (state.Phase < UpdatePhase.BackedUp)
            {
                if (state.PreviousVersion is not null || state.PreviousSchemaVersion is not null)
                {
                    var backupPath = Path.Combine(
                        _options.BackupsPath,
                        $"{state.OperationId:N}-{state.PreviousSchemaVersion ?? "empty"}.bak");
                    await _database.BackupAsync(backupPath, cancellationToken);
                    state.BackupPath = backupPath;
                }

                state.Phase = UpdatePhase.BackedUp;
                await _journal.SaveAsync(state, cancellationToken);
            }

            if (state.Phase < UpdatePhase.Migrated)
            {
                await _migrationRunner.MigrateAsync(
                    state.ReleasePath,
                    package.Manifest.TargetSchemaVersion,
                    cancellationToken);
                state.Phase = UpdatePhase.Migrated;
                await _journal.SaveAsync(state, cancellationToken);
            }

            if (state.Phase < UpdatePhase.Activated)
            {
                await _activeReleaseStore.ActivateAsync(package.Manifest.Version, cancellationToken);
                state.Phase = UpdatePhase.Activated;
                await _journal.SaveAsync(state, cancellationToken);
            }

            await _serviceController.StartAsync(cancellationToken);
            serviceStopped = false;

            if (!await _healthProbe.IsHealthyAsync(cancellationToken))
            {
                throw new InvalidOperationException("Yeni BranchBox sürümü health kontrolünden geçemedi.");
            }

            state.Phase = UpdatePhase.Healthy;
            state.LastError = null;
            await _journal.SaveAsync(state, cancellationToken);
            return state;
        }
        catch (Exception updateException)
        {
            var rollbackException = maintenanceStarted
                ? await TryRollbackAsync(state, serviceStopped, CancellationToken.None)
                : null;
            state.LastError = updateException.ToString();
            state.Phase = maintenanceStarted && rollbackException is null
                ? UpdatePhase.RolledBack
                : UpdatePhase.Failed;
            await _journal.SaveAsync(state, CancellationToken.None);

            if (rollbackException is not null)
            {
                throw new AggregateException("Güncelleme ve rollback başarısız oldu.", updateException, rollbackException);
            }

            throw;
        }
    }

    private async Task<BranchBoxUpdateState> GetOrCreateStateAsync(
        VerifiedBranchBoxPackage package,
        CancellationToken cancellationToken)
    {
        var state = await _journal.LoadAsync(cancellationToken);
        if (state is not null &&
            state.Phase is not UpdatePhase.RolledBack and not UpdatePhase.Failed &&
            string.Equals(state.PackagePath, package.PackagePath, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(state.TargetVersion, package.Manifest.Version, StringComparison.Ordinal))
        {
            return state;
        }

        state = new BranchBoxUpdateState
        {
            PackagePath = package.PackagePath,
            TargetVersion = package.Manifest.Version,
            Phase = UpdatePhase.Downloaded
        };
        await _journal.SaveAsync(state, cancellationToken);
        return state;
    }

    private static void EnsureRollbackIsSupported(
        BranchBoxPackageManifest manifest,
        BranchBoxUpdateState state)
    {
        if (state.PreviousVersion is null ||
            string.Equals(state.PreviousSchemaVersion, manifest.TargetSchemaVersion, StringComparison.Ordinal))
        {
            return;
        }

        if (state.PreviousSchemaVersion is null ||
            !manifest.RollbackSchemaVersions.Contains(state.PreviousSchemaVersion, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Paket mevcut şemaya güvenli rollback bildirmiyor: {state.PreviousSchemaVersion ?? "<boş>"}.");
        }
    }

    private async Task<Exception?> TryRollbackAsync(
        BranchBoxUpdateState state,
        bool serviceStopped,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!serviceStopped)
            {
                await _serviceController.StopAsync(cancellationToken);
            }

            if (state.BackupPath is not null)
            {
                await _database.RestoreAsync(state.BackupPath, cancellationToken);
            }

            if (state.PreviousVersion is not null)
            {
                await _activeReleaseStore.ActivateAsync(state.PreviousVersion, cancellationToken);
                await _serviceController.StartAsync(cancellationToken);
            }

            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
