using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Inventory.Services
{
    public interface ISupplierIngredientAppService : IApplicationService
    {
        /// <summary>
        /// Id'ye göre tedarikçi fiyatı getir
        /// </summary>
        Task<SupplierIngredientDto> GetAsync(Guid id);

        /// <summary>
        /// Sayfalı tedarikçi fiyatı listesi
        /// </summary>
        Task<PagedResultDto<SupplierIngredientDto>> GetListAsync(GetSupplierIngredientListDto input);

        /// <summary>
        /// Bir malzeme için tüm tedarikçilerin verilen tarihteki (varsayılan bugün) güncel
        /// fiyatlarını, base unit başına normalize edilmiş fiyatla birlikte karşılaştırmalı getirir.
        /// </summary>
        Task<List<IngredientSupplierPriceComparisonDto>> GetPriceComparisonAsync(Guid ingredientDefinitionId, DateTime? asOfDate = null);

        /// <summary>
        /// Yeni tedarikçi fiyatı oluştur. Aynı tedarikçi+malzeme için açık uçlu bir fiyat varsa
        /// otomatik kapatılır; tarih çakışması varsa hata verilir.
        /// </summary>
        Task<SupplierIngredientDto> CreateAsync(CreateSupplierIngredientDto input);

        /// <summary>
        /// Tedarikçi fiyatını güncelle
        /// </summary>
        Task<SupplierIngredientDto> UpdateAsync(Guid id, UpdateSupplierIngredientDto input);

        /// <summary>
        /// Tedarikçi fiyatını sil
        /// </summary>
        Task DeleteAsync(Guid id);

        /// <summary>
        /// Bir şubenin stok kaydı için tercih edilen tedarikçinin güncel fiyatını getirir.
        /// Para birimi uyuşmazsa hata verir; fiyat yoksa null döner.
        /// </summary>
        Task<SupplierIngredientDto?> GetCurrentPriceForIngredientAsync(Guid ingredientId, DateTime? asOfDate = null);

        /// <summary>
        /// Tedarikçi ve malzeme için güncel fiyatı getirir.
        /// Satın alma satırları için birim fiyat önerisinde kullanılır.
        /// </summary>
        Task<SupplierIngredientDto?> GetCurrentPriceAsync(Guid supplierId, Guid ingredientDefinitionId, DateTime? asOfDate = null);
    }
}
