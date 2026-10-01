using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface ISupplierIngredientRepository : IRepository<SupplierIngredient, Guid>
    {
        Task<List<SupplierIngredient>> GetListAsync(
            Guid? supplierId = null,
            Guid? ingredientDefinitionId = null,
            bool? isActive = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? supplierId = null,
            Guid? ingredientDefinitionId = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen geçerlilik aralığıyla çakışan (IsActive durumundan bağımsız) kayıtları getirir.
        /// </summary>
        Task<List<SupplierIngredient>> GetOverlappingAsync(
            Guid supplierId,
            Guid ingredientDefinitionId,
            DateTime validFrom,
            DateTime? validTo,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Aynı tedarikçi + malzeme için açık uçlu (ValidTo == null) en güncel kaydı getirir.
        /// </summary>
        Task<SupplierIngredient?> GetOpenEndedAsync(
            Guid supplierId,
            Guid ingredientDefinitionId,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen tarihte geçerli (ve aktif) fiyat kayıtlarını getirir. Domain kuralı gereği en
        /// fazla bir tane olmalıdır; birden fazla dönmesi çağıran tarafından veri hatası olarak
        /// ele alınmalıdır.
        /// </summary>
        Task<List<SupplierIngredient>> GetCurrentAsync(
            Guid supplierId,
            Guid ingredientDefinitionId,
            DateTime asOfDate,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Bir malzeme tanımı için, tüm tedarikçilerin verilen tarihte geçerli (ve aktif)
        /// fiyatlarını getirir (karşılaştırma sorgusu için).
        /// </summary>
        Task<List<SupplierIngredient>> GetCurrentListForDefinitionAsync(
            Guid ingredientDefinitionId,
            DateTime asOfDate,
            CancellationToken cancellationToken = default);
    }
}
