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
    /// Envanter sayımı (stock count) oturumu aggregate root'u (bkz. REST-146/164). Şube bazlıdır.
    /// Teorik tüketim (reçete x satış, REST-104) ile fiili sayım arasındaki farkı ölçer - kaçak,
    /// aşırı porsiyonlama ve kayıt dışı fire tespitinin ana aracıdır.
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

        /// <summary>Tüm aktif malzemeleri mi kapsıyor, yoksa seçilen bir alt kümeyi mi (bkz. REST-165 kısmi sayım).</summary>
        public bool IsFullCount { get; private set; }

        /// <summary>
        /// Satırların teorik stok/maliyetinin donduğu an. Yalnızca bilgi amaçlı değil - onay
        /// ekranı bu andan sonra oluşan stok hareketlerini bulup uyarı gösterir (bkz. REST-167).
        /// Start() çağrılana kadar (Taslak durumunda) null'dır.
        /// </summary>
        public DateTime? SnapshotTime { get; private set; }

        public string? Notes { get; private set; }

        public Guid? ApprovedByUserId { get; private set; }

        public DateTime? ApprovedAt { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<StockCountLine> Lines { get; private set; }

        /// <summary>
        /// bkz. REST-208 - yalnızca kısmi sayımda (IsFullCount=false) doludur: Taslak'ta seçilen
        /// malzeme kapsamı, StartAsync çağrılıp teorik miktar/maliyet TAZE okunana kadar burada
        /// bekletilir. Sorgulanabilir bir domain kavramı DEĞİL, yalnızca Create→Start arası köprü
        /// kuran dahili bir alan - CSV olarak saklanması bilinçli: hiçbir yerde SQL ile sorgulanmaz/
        /// join edilmez, tek okuyucusu StartAsync; ayrı bir owned-collection tablosu (Recipe'nin
        /// Subrecipes'ı JSON'dan ilişkisel tabloya taşımasının aksine) orantısız olurdu.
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
        /// bkz. REST-208 - kısmi sayımda Taslak'ta seçilen malzeme kapsamını saklar; yalnızca
        /// Draft'ta çağrılabilir (Start() sonrası kapsam değişmez).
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
        /// Oturumu Sayımda durumuna geçirir ve kapsamdaki her malzeme için teorik stok/maliyeti
        /// DONDURARAK satır oluşturur (bkz. REST-165). "Dondurma", canlı stok hareketlerini
        /// ENGELLEMEZ - servis sürerken satış devam eder, yalnızca bu satırlardaki kopya değişmez.
        /// seeds, çağıran taraf (AppService) tarafından o anki Ingredient verilerinden önceden
        /// yüklenmiş olmalı - aggregate başka bir aggregate'e doğrudan erişmez.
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
        /// Yalnızca Sayımda durumunda satır düzenlenebilir - onaylanan/iptal edilen oturum salt okunur.
        /// bkz. REST-212 - theoreticalQuantityAtCountTime, çağıran taraf (AppService) tarafından bu
        /// ÇAĞRI ANINDA ilgili Ingredient'ten TAZE okunmuş olmalı; yalnızca actualQuantity dolu
        /// geçildiğinde kullanılır (bkz. StockCountLine.SetActualQuantity).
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
