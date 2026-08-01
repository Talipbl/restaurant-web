using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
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

        public OrderManager(
            IRepository<OrderSequence, Guid> sequenceRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository)
        {
            _sequenceRepository = sequenceRepository;
            _organizationUnitRepository = organizationUnitRepository;
        }

        public virtual async Task<Entities.Order> CreateOrderAsync(Guid organizationUnitId)
        {
            var orderNumber = await GenerateOrderNumberAsync(organizationUnitId);
            return new Entities.Order(GuidGenerator.Create(), organizationUnitId, orderNumber);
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
