using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Restaurant.Persistence.Data;

public sealed class DatabaseSchemaMigrator : IDatabaseSchemaMigrator, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public DatabaseSchemaMigrator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync(
        string? expectedSchemaVersion = null,
        CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(
            async database =>
            {
                await database.MigrateAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(expectedSchemaVersion))
                {
                    var applied = await database.GetAppliedMigrationsAsync(cancellationToken);
                    var current = applied.LastOrDefault();
                    if (!string.Equals(current, expectedSchemaVersion, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            $"Migration tamamlandı ancak beklenen şema oluşmadı. " +
                            $"Beklenen: {expectedSchemaVersion}, mevcut: {current ?? "<boş>"}.");
                    }
                }
            });
    }

    public Task<string?> GetCurrentSchemaVersionAsync(CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(async database =>
        {
            var applied = await database.GetAppliedMigrationsAsync(cancellationToken);
            return applied.LastOrDefault();
        });
    }

    public Task EnsureReadyForStartupAsync(CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(async database =>
        {
            var databaseCreator = database.GetService<IRelationalDatabaseCreator>();
            var databaseExists = await databaseCreator.ExistsAsync(cancellationToken);
            var applied = databaseExists
                ? (await database.GetAppliedMigrationsAsync(cancellationToken)).ToArray()
                : [];

            // İlk kurulumda korunacak eski şema/veri yoktur. Veritabanını burada oluşturmak,
            // kurulumdan sonra servisin ayrıca elle migration komutu beklemesini önler.
            if (!databaseExists || applied.Length == 0)
            {
                await database.MigrateAsync(cancellationToken);
                return;
            }

            var pending = (await database.GetPendingMigrationsAsync(cancellationToken)).ToArray();
            if (pending.Length == 0)
            {
                return;
            }

            throw new InvalidOperationException(
                $"BranchBox veritabanında {pending.Length} bekleyen migration var. " +
                $"Mevcut şema: {applied[^1]}; sıradaki migration: {pending[0]}. " +
                "Mevcut bir veritabanını servis başlangıcında otomatik güncellemek yedek ve rollback " +
                "garantilerini atlar. İmzalı paket updater'ını veya --migrate-database komutunu kullanın.");
        });
    }

    private async Task ExecuteAsync(Func<DatabaseFacade, Task> action)
    {
        await ExecuteAsync(async database =>
        {
            await action(database);
            return true;
        });
    }

    private async Task<TResult> ExecuteAsync<TResult>(Func<DatabaseFacade, Task<TResult>> action)
    {
        using var scope = _serviceProvider.CreateScope();
        var unitOfWorkManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

        using var uow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        var dbContext = await scope.ServiceProvider
            .GetRequiredService<IDbContextProvider<WebDbContext>>()
            .GetDbContextAsync();

        var result = await action(dbContext.Database);
        await uow.CompleteAsync();
        return result;
    }
}
