using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Bir sayım oturumu (stock count session) - şube bazlıdır. Oluşturulduktan sonra yalnızca durum ve satırların actualQuantity'si değişebilir; CountNumber, IsFullCount, ScopeIngredientIds ve Notes değiştirilemez.
    /// </summary>
    public class StockCount : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        private static readonly Dictionary<StockCountStatus, StockCountStatus[]> AllowedTransitions = new()
        {
            [StockCountStatus.Draft] = new[] { StockCountStatus.Counting, StockCountStatus.Cancelled },
            [StockCountStatus.Counting] = new[] { StockCountStatus.Approved, StockCountStatus.Cancelled },
            [StockCountStatus.Approved] = Array.Empty<StockCountStatus>(),
            [StockCountStatus.Cancelled] = Array.Empty<StockCountStatus>()
        };

        public string CountNumber { get; private set; }

        public StockCountStatus Status { get; private set; }

        /// <summary>
        /// Tam sayım mı (true) yoksa kısmi sayım mı (false)? Kısmi sayımda yalnızca ScopeIngredientIds'deki malzemeler sayılır.
        /// </summary>
        public bool IsFullCount { get; private set; }

        /// <summary>
        /// Sayımın başlatıldığı anın teorik stok/maliyet snapshot zamanı. Başlatılmadan önce null, başlatıldıktan sonra değişmez.
        /// </summary>
        public DateTime? SnapshotTime { get; private set; }

        public string? Notes { get; private set; }

        public Guid? ApprovedByUserId { get; private set; }

        public DateTime? ApprovedAt { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<StockCountLine> Lines { get; private set; }

        /// <summary>
        /// Kısmi sayımda sayılacak malzemelerin IngredientId'leri. CSV formatında saklanır; yalnızca Draft durumunda çağrılabilir (Start() sonrası değişmez).
        /// </summary>
        private string? ScopeIngredientIdsCsv { get; set; }

        public IReadOnlyList<Guid> ScopeIngredientIds =>
            string.IsNullOrEmpty(ScopeIngredientIdsCsv)
                ? Array.Empty<Guid>()
                : ScopeIngredientIdsCsv.Split(',').Select(Guid.Parse).ToList();

        protected StockCount()
        {
            Lines = new List<StockCountLine>();
        }

        public StockCount(
            Guid id,
            Guid organizationUnitId,
            string countNumber,
            bool isFullCount,
            string? notes = null
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetCountNumber(countNumber);
            IsFullCount = isFullCount;
            Notes = notes;

            Status = StockCountStatus.Draft;
            Lines = new List<StockCountLine>();
        }

        public void SetCountNumber(string countNumber)
        {
            CountNumber = Check.NotNullOrWhiteSpace(countNumber, nameof(countNumber), StockCountConsts.MaxCountNumberLength);
        }

        /// <summary>
        /// Kısmi sayımda sayılacak malzemelerin IngredientId'lerini ayarlar. Sadece Draft durumunda çağrılabilir; Start() sonrası değiştirilemez.
        /// </summary>
        public void SetScope(IEnumerable<Guid> ingredientIds)
        {
            if (Status != StockCountStatus.Draft)
            {
                throw new BusinessException(InventoryErrorCodes.StockCountNotEditableInCurrentStatus)
                    .WithData("Status", Status);
            }

            ScopeIngredientIdsCsv = string.Join(",", ingredientIds.Distinct());
        }

        /// <summary>
        /// Sayım oturumunu başlatır. Başlatıldıktan sonra satırlar eklenemez/silinemez; yalnızca actualQuantity güncellenebilir. SnapshotTime, çağıran taraf (AppService) tarafından bu çağrı anında ilgili Ingredient'ten TAZE okunmuş olmalı.
        /// </summary>
        public void Start(IEnumerable<(Guid IngredientId, decimal TheoreticalQuantity, decimal UnitCostAtSnapshot)> seeds, DateTime snapshotTime)
        {
            EnsureTransition(StockCountStatus.Counting);

            var seedList = seeds.ToList();

            if (seedList.Count == 0)
            {
                throw new BusinessException(InventoryErrorCodes.StockCountMustHaveAtLeastOneLine);
            }

            if (seedList.Select(s => s.IngredientId).Distinct().Count() != seedList.Count)
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateIngredientInStockCount);
            }

            foreach (var seed in seedList)
            {
                Lines.Add(new StockCountLine(seed.IngredientId, seed.TheoreticalQuantity, seed.UnitCostAtSnapshot));
            }

            SnapshotTime = snapshotTime;
            Status = StockCountStatus.Counting;
        }

        /// <summary>
        /// Sayım satırının actualQuantity'sini ayarlar. Sadece Counting durumunda çağrılabilir. TheoreticalQuantityAtCountTime, sayım anında ilgili Ingredient'ten TAZE okunmuş olmalı.
        /// </summary>
        public void SetLineActualQuantity(Guid ingredientId, decimal? actualQuantity, decimal? theoreticalQuantityAtCountTime, DateTime countedAt)
        {
            EnsureCounting();

            var line = GetLineOrThrow(ingredientId);
            line.SetActualQuantity(actualQuantity, theoreticalQuantityAtCountTime, countedAt);
        }

        /// <summary>
        /// Onay - stok/maliyet güncellemesi (delta olarak Adjustment hareketi) AppService
        /// tarafında InventoryManager üzerinden yapılır; bu metot yalnızca durum geçişini yönetir.
        /// </summary>
        public void Approve(Guid approvedByUserId, DateTime approvedAt)
        {
            EnsureTransition(StockCountStatus.Approved);

            Status = StockCountStatus.Approved;
            ApprovedByUserId = approvedByUserId;
            ApprovedAt = approvedAt;
        }

        public void Cancel()
        {
            EnsureTransition(StockCountStatus.Cancelled);

            Status = StockCountStatus.Cancelled;
        }

        private void EnsureCounting()
        {
            if (Status != StockCountStatus.Counting)
            {
                throw new BusinessException(InventoryErrorCodes.StockCountNotEditableInCurrentStatus)
                    .WithData("Status", Status);
            }
        }

        private StockCountLine GetLineOrThrow(Guid ingredientId)
        {
            var line = Lines.FirstOrDefault(l => l.IngredientId == ingredientId);

            if (line == null)
            {
                throw new BusinessException(InventoryErrorCodes.StockCountLineNotFound);
            }

            return line;
        }

        private void EnsureTransition(StockCountStatus target)
        {
            if (!AllowedTransitions[Status].Contains(target))
            {
                throw new BusinessException(InventoryErrorCodes.InvalidStockCountStatusTransition)
                    .WithData("CurrentStatus", Status)
                    .WithData("TargetStatus", target);
            }
        }
    }
}
