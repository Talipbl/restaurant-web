using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Açık sipariş sayısını sağlayan bir arayüzdür. Bu arayüz, belirli bir organizasyon birimi için açık siparişlerin sayısını almak amacıyla kullanılabilir.
    /// </summary>
    public interface IOpenOrderCountProvider
    {
        Task<int> GetOpenOrderCountAsync(Guid organizationUnitId);
    }
}
