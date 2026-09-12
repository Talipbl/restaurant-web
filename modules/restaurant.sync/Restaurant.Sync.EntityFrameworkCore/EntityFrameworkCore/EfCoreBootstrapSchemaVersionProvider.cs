using Microsoft.EntityFrameworkCore;
using Restaurant.Sync.Bootstrap;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Sync.EntityFrameworkCore;

/// <summary>
/// bkz. REST-319 - şema sürümünü EF'in migration geçmişinden okur: en son uygulanmış
/// migration'ın adı.
///
/// <para>
/// Elle tutulan bir sürüm numarası tercih edilmedi; migration eklendiğinde güncellenmesi
/// unutulur ve o andan sonra kontrol sessizce yanlış çalışırdı. Şemanın kendisi zaten bir sürüm
/// taşıyor.
/// </para>
/// </summary>
public class EfCoreBootstrapSchemaVersionProvider : IBootstrapSchemaVersionProvider, ITransientDependency
{
    private readonly IDbContextProvider<ISyncDbContext> _dbContextProvider;

    public EfCoreBootstrapSchemaVersionProvider(IDbContextProvider<ISyncDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public async Task<string> GetAsync()
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();

        // Migration geçmişi olmayan bir veritabanında (test host'ları EnsureCreated kullanıyor)
        // bu çağrı boş liste döner ya da tabloyu bulamaz; ikisi de "bilinmiyor" demektir.
        try
        {
            var applied = await dbContext.Database.GetAppliedMigrationsAsync();
            var last = applied.LastOrDefault();

            return string.IsNullOrWhiteSpace(last) ? BootstrapSchemaVersion.Unknown : last;
        }
        catch
        {
            return BootstrapSchemaVersion.Unknown;
        }
    }
}
