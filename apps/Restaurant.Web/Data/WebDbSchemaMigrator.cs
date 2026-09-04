using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

using Restaurant.Persistence.Data;

namespace Restaurant.Web.Data;

public class WebDbSchemaMigrator : ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public WebDbSchemaMigrator(
        IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync()
    {
        /* DbContext IServiceProvider'dan (doğrudan enjekte edilmek yerine) çözülür ki o anki
         * kapsamın/kiracının bağlantı dizesi kullanılabilsin.
         *
         * Erişim IDbContextProvider üzerinden yapılır: ABP'nin AddAbpDbContext'i SOMUT DbContext
         * tipini konteynere kaydetmez, bu yüzden GetRequiredService<WebDbContext>()
         * "ComponentNotRegistered" ile patlar. Sağlayıcı ayrıca bağlantı dizesi çözümlemesini de
         * üstlenir.
         *
         * Sağlayıcı bir unit of work bekler; migration şema değiştirdiği için UoW transaction'sız
         * açılır (DDL'i tek bir transaction'a hapsetmek SQL Server'da istenmez).
         */
        using var scope = _serviceProvider.CreateScope();

        var unitOfWorkManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

        using var uow = unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var dbContext = await scope.ServiceProvider
            .GetRequiredService<IDbContextProvider<WebDbContext>>()
            .GetDbContextAsync();

        await dbContext.Database.MigrateAsync();

        await uow.CompleteAsync();
    }
}
