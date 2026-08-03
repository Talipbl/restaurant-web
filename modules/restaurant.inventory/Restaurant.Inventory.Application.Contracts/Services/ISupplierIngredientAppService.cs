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
        /// Bir şubenin stok kaydı (Ingredient) için, tercih edilen tedarikçinin verilen tarihteki
        /// güncel fiyatını getirir. Fiyatın para birimi Ingredient.Currency ile uyuşmuyorsa hata
        /// verilir - bu kontrol, fiyatın bir Ingredient'e uygulanmasından önce yapılması gereken
        /// para birimi doğrulamasıdır (bkz. REST-150). Tercih edilen tedarikçi tanımlı değilse veya
        /// güncel bir fiyat yoksa null döner.
        /// </summary>
        Task<SupplierIngredientDto?> GetCurrentPriceForIngredientAsync(Guid ingredientId, DateTime? asOfDate = null);

        /// <summary>
        /// Verilen tedarikçi + malzeme tanımı için, verilen tarihteki (varsayılan bugün) güncel
        /// fiyatı getirir - satın alma sipariş satırı eklenirken birim fiyatı önermek için
        /// kullanılır (bkz. REST-154). Fiyat yoksa null döner (uygulama tarafı boş bırakıp uyarı
        /// gösterir); bu metot Ingredient'e özgü para birimi kontrolü YAPMAZ (bkz.
        /// GetCurrentPriceForIngredientAsync) - satın alma siparişi kendi para birimini taşır.
        /// </summary>
        Task<SupplierIngredientDto?> GetCurrentPriceAsync(Guid supplierId, Guid ingredientDefinitionId, DateTime? asOfDate = null);
    }
}
