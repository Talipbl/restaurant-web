using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.OrderSuggestionDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    /// <summary>Otomatik sipariş önerisi kalıcı bir aggregate değildir, her istekte anlık hesaplanır.</summary>
    public interface IOrderSuggestionAppService : IApplicationService
    {
        Task<List<OrderSuggestionDto>> GetListAsync();

        /// <summary>
        /// Seçilen öneri satırlarını, tedarikçiye göre gruplayarak birer taslak (Draft)
        /// PurchaseOrder'a dönüştürür - her tedarikçi için ayrı bir sipariş oluşur.
        /// </summary>
        Task<List<PurchaseOrderDto>> ConvertToPurchaseOrdersAsync(ConvertOrderSuggestionsToPurchaseOrdersDto input);
    }
}
