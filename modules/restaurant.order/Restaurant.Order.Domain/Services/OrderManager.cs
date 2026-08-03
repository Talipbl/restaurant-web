using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using Restaurant.Products.Entities;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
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
    /// Order oluşturma, şube+gün bazlı benzersiz sipariş numarası üretimi ve satır yaşam döngüsü
    /// (mutfağa gönderme, İkram/Zayi/İptal) koordinasyonunu yöneten domain servisi.
    /// Numara formatı: {ŞubeKodu}-{yyyyMMdd}-{Sıra} (ör. 00001-20260801-0001).
    /// Bu sınıf saf domain katmanındadır - event publish etme sorumluluğu YOKTUR (Domain projesi
    /// Application.Contracts'a veya event bus paketine bağımlı değildir); hangi satırların
    /// mutfağa gittiğini/İkram-Zayi olduğunu geriye OrderLine listesi olarak döner, bu listeleri
    /// Etos'a çevirip yayınlamak OrderAppService'in işidir (bkz. REST-103/104/130/192).
    /// </summary>
    public class OrderManager : DomainService
    {
        private const int MaxConcurrencyRetryCount = 3;

        private static readonly OrderLineStatus[] NonTerminalLineStatuses =
        {
            OrderLineStatus.New, OrderLineStatus.InKitchen, OrderLineStatus.Ready, OrderLineStatus.Delivered
        };

        private readonly IRepository<OrderSequence, Guid> _sequenceRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly ITableRepository _tableRepository;
        private readonly IDataFilter _dataFilter;

        public OrderManager(
            IRepository<OrderSequence, Guid> sequenceRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            ITableRepository tableRepository,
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

        /// <summary>
        /// Tüm siparişi iptal eder ve mutfağa gönderilmiş (dolayısıyla stoktan düşülmüş olabilecek)
        /// satırları Zayi'ye çevirir. Bu dönüşümün YENİ olarak hangi satırlarda gerçekleştiğini
        /// (Cancel() çağrılmadan önceki duruma göre) geriye döner - çağıran taraf (OrderAppService)
        /// bu satırlar için Inventory'ye stok telafi bildirimi yayınlar (bkz. REST-137).
        /// </summary>
        public virtual async Task<IReadOnlyList<OrderLine>> CancelOrderAsync(
            Entities.Order order, WasteReason? wasteReason, string? wasteReasonNote)
        {
            var linesBecomingWaste = order.Lines
                .Where(l => l.FiredAt != null && NonTerminalLineStatuses.Contains(l.Status))
                .ToList();

            order.Cancel(wasteReason, wasteReasonNote);
            await ReleaseTableIfNeededAsync(order);

            return linesBecomingWaste;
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

        #region Satır yaşam döngüsü (REST-104/119/192/193/194)

        /// <summary>
        /// Seçili satırları Mutfakta'ya alır; FiredAt damgasını Order kendisi atar (bkz. REST-104
        /// sorumluluk dağılımı - Order, Inventory'nin stok düşümünün gerçekten başarılı olup
        /// olmadığını bilemeyeceğinden, damga "mutfağa gönderildi" anlamına gelir, "stok düşüldü"
        /// anlamına gelmez). Geriye dönen liste, OrderAppService'in OrderLineFiredEto yayınlaması
        /// için kullanılır.
        /// </summary>
        public virtual IReadOnlyList<OrderLine> FireLines(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            var lines = ResolveLines(order, lineIds);
            order.FireLines(lines, Clock.Now);
            return lines;
        }

        public virtual void MarkLinesReady(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            foreach (var line in ResolveLines(order, lineIds))
            {
                order.MarkLineReady(line);
            }
        }

        public virtual void MarkLinesDelivered(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            foreach (var line in ResolveLines(order, lineIds))
            {
                order.MarkLineDelivered(line);
            }
        }

        /// <summary>Mutfağa gitmemiş (Yeni) satırı iptal eder - stok hiç hareket etmediğinden Inventory'ye bildirim gerekmez.</summary>
        public virtual void VoidLine(Entities.Order order, int lineId)
        {
            order.VoidLine(ResolveLine(order, lineId));
        }

        /// <summary>Geriye dönen satır, OrderAppService'in OrderLineVoidedEto (Type=Comp) yayınlaması için kullanılır.</summary>
        public virtual OrderLine CompLine(Entities.Order order, int lineId)
        {
            var line = ResolveLine(order, lineId);
            order.CompLine(line);
            return line;
        }

        /// <summary>Geriye dönen satır, OrderAppService'in OrderLineVoidedEto (Type=Waste) yayınlaması için kullanılır.</summary>
        public virtual OrderLine WasteLine(Entities.Order order, int lineId, WasteReason reason, string? note)
        {
            var line = ResolveLine(order, lineId);
            order.WasteLine(line, reason, note);
            return line;
        }

        private static OrderLine ResolveLine(Entities.Order order, int lineId)
        {
            var line = order.Lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null)
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound)
                    .WithData("OrderId", order.Id)
                    .WithData("LineId", lineId);
            }

            return line;
        }

        private static List<OrderLine> ResolveLines(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            var lines = order.Lines.Where(l => lineIds.Contains(l.Id)).ToList();

            if (lines.Count != lineIds.Count)
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound)
                    .WithData("OrderId", order.Id);
            }

            return lines;
        }

        #endregion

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
