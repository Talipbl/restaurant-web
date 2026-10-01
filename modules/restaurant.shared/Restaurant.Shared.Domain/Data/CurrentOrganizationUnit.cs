using System;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Uygulamanın geçerli organizasyon birimini temsil eden bir sınıf. Bu sınıf, uygulama genelinde geçerli organizasyon birimini yönetmek için kullanılır.
    /// </summary>
    public class CurrentOrganizationUnit : ICurrentOrganizationUnit, ISingletonDependency
    {
        private static readonly AsyncLocal<Guid?> CurrentId = new();

        public Guid? Id => CurrentId.Value;

        public void Change(Guid? organizationUnitId)
        {
            CurrentId.Value = organizationUnitId;
        }
    }
}
