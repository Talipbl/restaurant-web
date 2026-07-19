using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Shared.Data
{
    public interface IOrganizationUnitScopeProvider
    {
        /// <summary>
        /// Erişilebilir OU listesini veritabanından taze olarak ÇEKER; AMBIENT durumu MUTATE ETMEZ.
        /// .NET'te bir async metodun içinde yapılan AsyncLocal mutasyonu, o metot geri döndükten
        /// sonra ÇAĞIRANA asla yansımaz (bu, iç await olsun ya da olmasın geçerlidir - salt "async"
        /// olarak işaretlenmiş olması yeterlidir). Bu yüzden fetch (async) ve commit (senkron)
        /// bilinçli olarak ayrıldı: mutasyonun ÇAĞIRANIN kendi (senkron) bağlamında, doğrudan
        /// CommitAccessibleOrganizationUnitIds ile yapılması gerekir - tipik olarak request
        /// pipeline'ının en başındaki middleware'de, next(context)'ten ÖNCE.
        /// </summary>
        Task<IReadOnlyList<Guid>> FetchAccessibleOrganizationUnitIdsAsync();

        /// <summary>
        /// SENKRON: erişilebilir OU listesini ambient (AsyncLocal) duruma yazar. Senkron olduğu için
        /// çağıranın kendi bağlamında kalıcıdır ve o çağıranın yaptığı SONRAKİ/NESTED (ileri yönlü)
        /// çağrılara doğru akar (ör. middleware'in next(context) çağrısı).
        /// </summary>
        void CommitAccessibleOrganizationUnitIds(IReadOnlyList<Guid> ids);

        /// <summary>
        /// Accessible OU ids for current user (including children). Empty means no access.
        /// Safe to read synchronously, ANCAK sadece IsLoaded true olduğunda güncel veriyi yansıtır.
        /// Okumadan önce, kullanan kod kendi (senkron devam eden) akışında
        /// FetchAccessibleOrganizationUnitIdsAsync + CommitAccessibleOrganizationUnitIds'i çağırmış
        /// olmalı (bkz. middleware'ler ve OrganizationUnitContextAppService).
        /// </summary>
        IReadOnlyList<Guid> AccessibleOrganizationUnitIds { get; }

        bool IsLoaded { get; }

        Task<bool> IsAccessibleAsync(Guid organizationUnitId);
    }
}
