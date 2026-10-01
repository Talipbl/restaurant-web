using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Ambient (AsyncLocal) olarak erişilebilir OU Id'lerini tutar ve yönetir. Bu servis, EF Core global query filter'ları için gerekli olan "current user's accessible organization units" bilgisini sağlar.
    /// </summary>
    public interface IOrganizationUnitScopeProvider
    {
        /// <summary>
        /// Erişilebilir OU Id'lerini veritabanından asenkron olarak getirir. Bu metod, kullanıcıya ait erişim haklarını kontrol etmek için kullanılabilir.
        /// </summary>
        Task<IReadOnlyList<Guid>> FetchAccessibleOrganizationUnitIdsAsync();

        /// <summary>
        /// Erişilebilir OU Id'lerini ambient (AsyncLocal) olarak kaydeder. Bu metod, FetchAccessibleOrganizationUnitIdsAsync metodundan sonra çağrılmalıdır.
        /// </summary>
        void CommitAccessibleOrganizationUnitIds(IReadOnlyList<Guid> ids);

        /// <summary>
        /// Erişilebilir OU Id'lerini ambient (AsyncLocal) olarak tutar. Bu property, FetchAccessibleOrganizationUnitIdsAsync metodundan sonra CommitAccessibleOrganizationUnitIds metodunun çağrılıp çağrılmadığını kontrol etmek için kullanılabilir.
        /// </summary>
        IReadOnlyList<Guid> AccessibleOrganizationUnitIds { get; }

        bool IsLoaded { get; }

        Task<bool> IsAccessibleAsync(Guid organizationUnitId);
    }
}
