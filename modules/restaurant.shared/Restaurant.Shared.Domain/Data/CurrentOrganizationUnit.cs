using System;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Singleton + AsyncLocal olarak kayıtlı (ICurrentTenant/ICurrentUser'daki ABP deseniyle aynı).
    /// EF Core, DbContext başına modeli (dolayısıyla global query filter closure'ını) TEK SEFERLİK
    /// oluşturup process ömrü boyunca cache'liyor. Bu servis Scoped olsaydı, closure yalnızca
    /// modeli ilk tetikleyen isteğin CurrentOrganizationUnit örneğini yakalar ve o andaki Id değerine
    /// sonsuza dek kilitlenirdi - sonraki tüm istekler (ve kullanıcılar) o ilk değeri görürdü.
    /// AsyncLocal, aynı tekil örnek üzerinden her mantıksal çağrı akışı (request) için ayrı bir
    /// değer taşıdığından bu sorunu ortadan kaldırır.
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
