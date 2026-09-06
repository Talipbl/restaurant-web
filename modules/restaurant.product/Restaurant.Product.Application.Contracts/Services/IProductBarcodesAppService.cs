using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Bir ürün varyantına birden fazla satış/tedarikçi barkodu tanımlamak ve
    /// satış akışında barkoddan varyant çözmek için kullanılır. Barkod bağımsız bir kavram değildir, varyantın bir özelliğidir.
    /// </summary>
    public interface IProductBarcodesAppService : IApplicationService
    {
        Task<List<ProductBarcodeDto>> GetListAsync(Guid productVariantId);

        Task<ProductBarcodeDto> CreateAsync(Guid productVariantId, CreateOrUpdateProductBarcodeDto input);

        Task<ProductBarcodeDto> UpdateAsync(Guid id, CreateOrUpdateProductBarcodeDto input);

        Task DeleteAsync(Guid id);

        Task<ProductBarcodeDto> ActivateAsync(Guid id);

        /// <summary>Pasifleştirilen barkod satış aramasında dönmez; değeri başka bir varyantta yeniden kullanılabilir hâle gelir.</summary>
        Task<ProductBarcodeDto> DeactivateAsync(Guid id);

        /// <summary>
        /// Okutulan/yazılan değerden satılabilir varyantı çözer. Önce aktif barkodlara, bulunamazsa
        /// ProductVariant.Code'a bakılır (eski davranış bozulmaz). Eşleşme yoksa null döner -
        /// bulunamayan barkod istisna DEĞİLDİR, POS'un kullanıcıya kendi mesajını göstermesi gerekir.
        /// </summary>
        Task<BarcodeLookupResultDto?> LookupAsync(string value);
    }
}
