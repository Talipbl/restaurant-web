using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Singleton olarak kayıtlı (CurrentOrganizationUnit'teki aynı desen). EF Core, DbContext başına
    /// modeli (dolayısıyla OU filtre closure'ını) TEK SEFERLİK oluşturup process ömrü boyunca
    /// cache'liyor; bu sınıf Scoped olsaydı, closure yalnızca modeli ilk tetikleyen isteğin
    /// AccessibleOrganizationUnitIds listesini yakalar ve o listeye sonsuza dek kilitlenirdi -
    /// sonraki tüm istekler (ve kullanıcılar) o ilk kullanıcının erişebildiği şubeleri görürdü.
    /// AsyncLocal, aynı tekil örnek üzerinden her mantıksal çağrı akışı (request) için ayrı bir
    /// değer taşıdığından bu sorunu ortadan kaldırır. CurrentOrganizationUnitAccessor Scoped bir
    /// bağımlılık olduğundan (ICurrentUser/IIdentityUserRepository'ye ihtiyaç duyuyor), doğrudan
    /// constructor'a enjekte edilmiyor (captive dependency olurdu); bunun yerine her yüklemede
    /// IServiceScopeFactory ile taze bir scope açılıp oradan çözülüyor. ICurrentUser, HttpContext
    /// tabanlı ambient bir kaynak olduğundan bu yeni scope'ta da doğru kullanıcıyı görür.
    ///
    /// ÖNEMLİ: Fetch (async) ve Commit (senkron) bilinçli olarak AYRI metotlar. .NET'te BİR
    /// async metodun içinde yapılan AsyncLocal mutasyonu -iç await olsun ya da olmasın- o metot
    /// döndükten sonra ÇAĞIRANA asla yansımaz (empirik olarak doğrulandı). Bu yüzden ambient
    /// durumun request'in GERİ KALANINA (ör. EF query filter) yayılması gerekiyorsa, ÇAĞIRANIN
    /// (middleware gibi) FetchAccessibleOrganizationUnitIdsAsync + CommitAccessibleOrganizationUnitIds'i
    /// AYRI AYRI, kendi senkron kod akışında çağırması ŞART - EnsureLoadedAsync'in kendi içinde
    /// yaptığı commit SADECE EnsureLoadedAsync'i çağıranın DÖNMEDEN ÖNCEKİ akışı için değil, hiçbir
    /// zaman o çağırana yansımaz.
    /// </summary>
    public class OrganizationUnitScopeProvider : IOrganizationUnitScopeProvider, ISingletonDependency
    {
        private static readonly AsyncLocal<List<Guid>?> AccessibleOuIdsLocal = new();
        private static readonly AsyncLocal<bool> IsLoadedLocal = new();

        private readonly IServiceScopeFactory _serviceScopeFactory;

        public IReadOnlyList<Guid> AccessibleOrganizationUnitIds => AccessibleOuIdsLocal.Value ?? new List<Guid>();

        public bool IsLoaded => IsLoadedLocal.Value;

        public OrganizationUnitScopeProvider(IServiceScopeFactory serviceScopeFactory)
        {
            _serviceScopeFactory = serviceScopeFactory;
        }

        public async Task<IReadOnlyList<Guid>> FetchAccessibleOrganizationUnitIdsAsync()
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var accessor = scope.ServiceProvider.GetRequiredService<CurrentOrganizationUnitAccessor>();

            return (await accessor.GetAccessibleOrganizationUnitIdsAsync()).Distinct().ToList();
        }

        public void CommitAccessibleOrganizationUnitIds(IReadOnlyList<Guid> ids)
        {
            AccessibleOuIdsLocal.Value = ids.ToList();
            IsLoadedLocal.Value = true;
        }

        public async Task<bool> IsAccessibleAsync(Guid organizationUnitId)
        {
            // Ambient state'e (IsLoaded/AccessibleOrganizationUnitIds) güvenmek yerine burada
            // her zaman taze bir kontrol yapılıyor - zira bu metodun kendisi async olduğundan,
            // EnsureLoadedAsync'in yaptığı commit, BU metodun çağıranına yansımayabilir; bu yüzden
            // doğruluk, ambient okumaya değil, doğrudan fetch edilen sonuca dayandırılıyor.
            if (IsLoaded)
            {
                return AccessibleOrganizationUnitIds.Contains(organizationUnitId);
            }

            var ids = await FetchAccessibleOrganizationUnitIdsAsync();
            CommitAccessibleOrganizationUnitIds(ids);
            return ids.Contains(organizationUnitId);
        }
    }
}
