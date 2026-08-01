using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// Order oluşturma ve şube+gün bazlı benzersiz sipariş numarası üretimini yöneten domain servisi.
    /// Numara formatı: {ŞubeKodu}-{yyyyMMdd}-{Sıra} (ör. 00001-20260801-0001).
    /// </summary>
    public class OrderManager : DomainService
    {
        private const int MaxConcurrencyRetryCount = 3;

        private readonly IRepository<OrderSequence, Guid> _sequenceRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<Table, Guid> _tableRepository;
        private readonly IDataFilter _dataFilter;

        public OrderManager(
            IRepository<OrderSequence, Guid> sequenceRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<Table, Guid> tableRepository,
            IDataFilter dataFilter)
        {
            _sequenceRepository = sequenceRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _tableRepository = tableRepository;
            _dataFilter = dataFilter;
        }

        /// <summary>
        /// DineIn siparişte masayı doldurulmuş işaretler (zaten doluysa reddeder) - REST-128.
        /// Diğer servis tiplerinde tableId null olmalı (bkz. Order.SetServiceType).
        /// </summary>
        public virtual async Task<Entities.Order> CreateOrderAsync(
            Guid organizationUnitId,
            ServiceType serviceType = ServiceType.Takeaway,
            Guid? tableId = null)
        {
            var orderNumber = await GenerateOrderNumberAsync(organizationUnitId);
            var order = new Entities.Order(GuidGenerator.Create(), organizationUnitId, orderNumber, serviceType, tableId);

            if (serviceType == ServiceType.DineIn)
            {
                var table = await _tableRepository.GetAsync(tableId!.Value);
                table.Occupy();
                await _tableRepository.UpdateAsync(table, autoSave: true);
            }

            return order;
        }

        /// <summary>
        /// order.Close()'u masa serbest bırakma ile birlikte yürütür. DineIn siparişlerde
        /// order.Close()'u DOĞRUDAN çağırmak yerine bu metod kullanılmalı - aksi halde masa
        /// dolu kalır (bkz. REST-128).
        /// </summary>
        public virtual async Task CloseOrderAsync(Entities.Order order)
        {
            order.Close();
            await ReleaseTableIfNeededAsync(order);
        }

        /// <summary>bkz. CloseOrderAsync - aynı gerekçeyle order.Cancel() yerine kullanılmalı.</summary>
        public virtual async Task CancelOrderAsync(Entities.Order order)
        {
            order.Cancel();
            await ReleaseTableIfNeededAsync(order);
        }

        private async Task ReleaseTableIfNeededAsync(Entities.Order order)
        {
            if (order.ServiceType != ServiceType.DineIn || order.TableId == null)
            {
                return;
            }

            var table = await _tableRepository.GetAsync(order.TableId.Value);
            table.Release();
            await _tableRepository.UpdateAsync(table, autoSave: true);
        }

        /// <summary>
        /// Siparişe satır ekler; birim maliyet, siparişin açıldığı şubenin
        /// ProductOrganizationUnit.Cost'undan otomatik okunup satıra donuk olarak yazılır (REST-99).
        /// Şube için kayıt yoksa veya Cost hesaplanmamışsa (null), satır yine oluşur - maliyet null
        /// kalır, 0 ile karıştırılmaz.
        /// </summary>
        public virtual async Task<OrderLine> AddLineAsync(
            Entities.Order order,
            Guid productId,
            decimal quantity,
            decimal unitPrice)
        {
            var unitCost = await GetProductCostAsync(productId, order.OrganizationUnitId);
            return order.AddLine(productId, quantity, unitPrice, unitCost);
        }

        /// <summary>
        /// Şube açıkça parametre olarak geldiğinden (order.OrganizationUnitId), ambient/current-OU'ya
        /// göre çalışan global IMultiOrganizationUnit filtresi burada bilinçli olarak devre dışı
        /// bırakılır (bkz. ProductManager - aynı desen).
        /// </summary>
        private async Task<decimal?> GetProductCostAsync(Guid productId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductId == productId && x.OrganizationUnitId == organizationUnitId);

                return link?.Cost;
            }
        }

        public virtual async Task<string> GenerateOrderNumberAsync(Guid organizationUnitId)
        {
            var today = Clock.Now.Date;

            var sequenceNumber = await ExecuteWithSequenceRetryAsync(organizationUnitId, async () =>
            {
                var queryable = await _sequenceRepository.GetQueryableAsync();
                var sequence = queryable.FirstOrDefault(s =>
                    s.OrganizationUnitId == organizationUnitId && s.SequenceDate == today);

                if (sequence == null)
                {
                    sequence = new OrderSequence(GuidGenerator.Create(), organizationUnitId, today);
                    await _sequenceRepository.InsertAsync(sequence, autoSave: true);
                    return sequence.LastNumber;
                }

                var next = sequence.GetNext();
                await _sequenceRepository.UpdateAsync(sequence, autoSave: true);
                return next;
            });

            var branchCode = await GetBranchCodeAsync(organizationUnitId);

            return $"{branchCode}-{today:yyyyMMdd}-{sequenceNumber:D4}";
        }

        private async Task<string> GetBranchCodeAsync(Guid organizationUnitId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);
            return OrganizationUnit.GetLastUnitCode(organizationUnit.Code);
        }

        /// <summary>
        /// InventoryManager.ExecuteWithConcurrencyRetryAsync ile aynı desen, iki çakışma türünü
        /// ayrı ayrı ele alır: (a) aynı gün için var olan sayaç satırının eşzamanlı UPDATE'i
        /// (AbpDbConcurrencyException - ConcurrencyStamp uyuşmazlığı), (b) günün ilk siparişinde
        /// eşzamanlı iki INSERT'in unique index'e çarpması (DbUpdateException). İkisi de "taze
        /// veriyle en baştan dene" ile çözülür.
        /// </summary>
        private async Task<T> ExecuteWithSequenceRetryAsync<T>(Guid organizationUnitId, Func<Task<T>> action)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await action();
                }
                catch (AbpDbConcurrencyException ex)
                {
                    if (attempt >= MaxConcurrencyRetryCount)
                    {
                        throw new BusinessException(OrderErrorCodes.OrderNumberConcurrencyConflict)
                            .WithData("OrganizationUnitId", organizationUnitId);
                    }

                    await ReloadConflictingEntriesAsync(ex);
                }
                catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
                {
                    if (attempt >= MaxConcurrencyRetryCount)
                    {
                        throw new BusinessException(OrderErrorCodes.OrderNumberConcurrencyConflict)
                            .WithData("OrganizationUnitId", organizationUnitId);
                    }

                    DetachConflictingEntries(ex);
                }
            }
        }

        private static async Task ReloadConflictingEntriesAsync(AbpDbConcurrencyException exception)
        {
            if (exception.InnerException is not DbUpdateConcurrencyException concurrencyException)
            {
                return;
            }

            foreach (var entry in concurrencyException.Entries)
            {
                await entry.ReloadAsync();
            }
        }

        private static void DetachConflictingEntries(DbUpdateException exception)
        {
            foreach (var entry in exception.Entries)
            {
                entry.State = EntityState.Detached;
            }
        }
    }
}
