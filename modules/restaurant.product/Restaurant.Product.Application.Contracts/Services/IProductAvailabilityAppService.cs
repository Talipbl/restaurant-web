using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Bir ürünün hangi şubelerde (OrganizationUnit) satışa açık olduğunu yönetir.
    /// </summary>
    public interface IProductAvailabilityAppService : IApplicationService
    {
        /// <summary>
        /// Ürünü belirtilen şubede satışa açar.
        /// </summary>
        Task EnableAsync(Guid productId, Guid organizationUnitId);

        /// <summary>
        /// Ürünü belirtilen şubede satıştan kaldırır.
        /// </summary>
        Task DisableAsync(Guid productId, Guid organizationUnitId);

        /// <summary>
        /// Ürünün açık olduğu şube ID'lerini getirir.
        /// </summary>
        Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid productId);

        /// <summary>
        /// Verilen ürünlerin her biri için açık olduğu şube ID'lerini toplu getirir
        /// (liste ekranlarında N+1 sorgudan kaçınmak için).
        /// </summary>
        Task<Dictionary<Guid, List<Guid>>> GetOrganizationUnitIdsByProductIdsAsync(List<Guid> productIds);

        /// <summary>
        /// Ürünün açık olduğu şube listesini verilen listeyle birebir eşleşecek şekilde günceller
        /// (eksik olanlar eklenir, fazla olanlar kaldırılır).
        /// </summary>
        Task SetOrganizationUnitsAsync(Guid productId, List<Guid> organizationUnitIds);

        /// <summary>
        /// bkz. REST-203 - belirtilen şubede satışa açık ürün VARYANTLARINI getirir (şube menü/sipariş
        /// ekranı için - Order.AddLine artık bir ProductVariantId bekler, bu yüzden dönüş
        /// varyant-seviyesindedir; ProductLookupDto.Id = ProductVariant.Id).
        /// </summary>
        Task<PagedResultDto<ProductLookupDto>> GetAvailableProductsAsync(Guid organizationUnitId, GetProductListInput input);
    }
}
