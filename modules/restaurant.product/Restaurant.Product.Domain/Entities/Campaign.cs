using Restaurant.Products.Constants;
using Restaurant.Products.Enums;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-185 - zaman/gün/tarih-aralığı/ürün/varyant/kategori/menü/şube/kanal bazlı indirim
    /// kampanyası. Menu İLE AYNI desen (tenant-geneli paylaşılan master data, Code tenant-scoped
    /// unique, owned koleksiyonlarda "boş = kısıtsız, dolu = yalnızca listelenenler" felsefesi) -
    /// bu felsefe burada BEŞ scope boyutuna (OrganizationUnits/SalesChannels Menu'den, ProductVariants/
    /// Categories/Menus YENİ) genişletilmiştir. ProductVariants/Categories/Menus'un ÜÇÜ DE boşsa
    /// kampanya TÜM ürünlere uygular; herhangi biri doluysa BİRLEŞİM (OR) - bkz. IsApplicableToVariant.
    ///
    /// REST-204'ün pro-rata dağıtım mekanizmasını TÜKETİR (bkz. Order.DistributeProportionally,
    /// Order.ApplyCampaignDiscounts) - burada dağıtım mantığı YOKTUR, yalnızca kapsam/zaman/indirim
    /// tanımı tutulur; hesaplama OrderManager.RecalculateCampaignDiscountsAsync'tedir.
    /// </summary>
    public class Campaign : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public string Name { get; private set; }

        public string Code { get; private set; }

        public CampaignDiscountType DiscountType { get; private set; }

        /// <summary>Percentage ise 0'dan büyük, 100'e kadar (dahil) yüzde; FixedAmount ise 0'dan büyük tutar - bkz. SetDiscount.</summary>
        public decimal DiscountValue { get; private set; }

        /// <summary>null ise (EndTime de null) saat kısıtı yok - Menu.StartTime/EndTime İLE AYNI desen.</summary>
        public TimeOnly? StartTime { get; private set; }

        public TimeOnly? EndTime { get; private set; }

        public MenuDaysOfWeek ApplicableDays { get; private set; }

        /// <summary>
        /// bkz. REST-185 - "belirli tarih aralığı" AC'si; Menu'de YOK. StartTime/EndTime'ın aksine
        /// "ikisi de veya hiçbiri" ZORUNLU DEĞİL - yalnızca ValidFrom (süresiz başlangıç, süresiz
        /// bitiş) ya da yalnızca ValidTo (geçmişten beri, belirli tarihte biter) de geçerlidir.
        /// </summary>
        public DateTime? ValidFrom { get; private set; }

        public DateTime? ValidTo { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        /// <summary>Boş = tenant geneli (tüm şubelerde geçerli) - Menu.OrganizationUnits İLE AYNI.</summary>
        public List<CampaignOrganizationUnit> OrganizationUnits { get; private set; }

        /// <summary>Boş = tüm kanallarda geçerli - Menu.SalesChannels İLE AYNI.</summary>
        public List<CampaignSalesChannel> SalesChannels { get; private set; }

        /// <summary>Boş = (Categories/Menus de boşsa) tüm ürünlere uygular - bkz. IsApplicableToVariant.</summary>
        public List<CampaignProductVariant> ProductVariants { get; private set; }

        public List<CampaignCategory> Categories { get; private set; }

        public List<CampaignMenu> Menus { get; private set; }

        public Guid? TenantId { get; private set; }

        protected Campaign()
        {
            OrganizationUnits = new List<CampaignOrganizationUnit>();
            SalesChannels = new List<CampaignSalesChannel>();
            ProductVariants = new List<CampaignProductVariant>();
            Categories = new List<CampaignCategory>();
            Menus = new List<CampaignMenu>();
        }

        public Campaign(
            Guid id,
            string name,
            string code,
            CampaignDiscountType discountType,
            decimal discountValue,
            int displayOrder = 0
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            SetDiscount(discountType, discountValue);
            DisplayOrder = displayOrder;
            ApplicableDays = MenuDaysOfWeek.All;
            IsActive = true;
            OrganizationUnits = new List<CampaignOrganizationUnit>();
            SalesChannels = new List<CampaignSalesChannel>();
            ProductVariants = new List<CampaignProductVariant>();
            Categories = new List<CampaignCategory>();
            Menus = new List<CampaignMenu>();
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), CampaignConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), CampaignConsts.MaxCodeLength);
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        /// <summary>Percentage: 0 &lt; value &lt;= 100. FixedAmount: value &gt; 0.</summary>
        public void SetDiscount(CampaignDiscountType discountType, decimal discountValue)
        {
            if (discountType == CampaignDiscountType.Percentage && (discountValue <= 0 || discountValue > 100))
            {
                throw new BusinessException(ProductErrorCodes.InvalidCampaignDiscountValue)
                    .WithData("DiscountType", discountType)
                    .WithData("DiscountValue", discountValue);
            }

            if (discountType == CampaignDiscountType.FixedAmount && discountValue <= 0)
            {
                throw new BusinessException(ProductErrorCodes.InvalidCampaignDiscountValue)
                    .WithData("DiscountType", discountType)
                    .WithData("DiscountValue", discountValue);
            }

            DiscountType = discountType;
            DiscountValue = discountValue;
        }

        /// <summary>
        /// start/end: ikisi de null (saat kısıtı yok) VEYA ikisi de dolu olmalı - Menu.SetSchedule
        /// İLE AYNI. validFrom/validTo BAĞIMSIZ nullable - ama ikisi de doluysa validFrom &lt;= validTo olmalı.
        /// </summary>
        public void SetSchedule(TimeOnly? startTime, TimeOnly? endTime, MenuDaysOfWeek applicableDays, DateTime? validFrom, DateTime? validTo)
        {
            if (startTime.HasValue != endTime.HasValue)
            {
                throw new ArgumentException("StartTime and EndTime must both be set or both be null");
            }

            if (validFrom.HasValue && validTo.HasValue && validFrom.Value.Date > validTo.Value.Date)
            {
                throw new BusinessException(ProductErrorCodes.CampaignValidToBeforeValidFrom)
                    .WithData("ValidFrom", validFrom)
                    .WithData("ValidTo", validTo);
            }

            StartTime = startTime;
            EndTime = endTime;
            ApplicableDays = applicableDays;
            ValidFrom = validFrom;
            ValidTo = validTo;
        }

        public bool IsTenantWide => !OrganizationUnits.Any();

        public IReadOnlyList<Guid> OrganizationUnitIds => OrganizationUnits.Select(x => x.OrganizationUnitId).ToList();

        public void SetOrganizationUnits(IEnumerable<Guid> organizationUnitIds, IGuidGenerator guidGenerator)
        {
            OrganizationUnits = organizationUnitIds
                .Distinct()
                .Select(ouId => new CampaignOrganizationUnit(guidGenerator.Create(), ouId))
                .ToList();
        }

        public bool IsAvailableIn(Guid organizationUnitId)
        {
            return IsTenantWide || OrganizationUnits.Any(x => x.OrganizationUnitId == organizationUnitId);
        }

        public bool AppliesToAllChannels => !SalesChannels.Any();

        public IReadOnlyList<SalesChannel> ApplicableChannels => SalesChannels.Select(x => x.Channel).ToList();

        public void SetSalesChannels(IEnumerable<SalesChannel> channels)
        {
            SalesChannels = channels
                .Distinct()
                .Select(c => new CampaignSalesChannel(c))
                .ToList();
        }

        public bool IsAvailableForChannel(SalesChannel channel)
        {
            return AppliesToAllChannels || SalesChannels.Any(x => x.Channel == channel);
        }

        public IReadOnlyList<Guid> ProductVariantIds => ProductVariants.Select(x => x.ProductVariantId).ToList();

        public void SetProductVariants(IEnumerable<Guid> productVariantIds, IGuidGenerator guidGenerator)
        {
            ProductVariants = productVariantIds
                .Distinct()
                .Select(id => new CampaignProductVariant(guidGenerator.Create(), id))
                .ToList();
        }

        public IReadOnlyList<Guid> CategoryIds => Categories.Select(x => x.CategoryId).ToList();

        public void SetCategories(IEnumerable<Guid> categoryIds, IGuidGenerator guidGenerator)
        {
            Categories = categoryIds
                .Distinct()
                .Select(id => new CampaignCategory(guidGenerator.Create(), id))
                .ToList();
        }

        public IReadOnlyList<Guid> MenuIds => Menus.Select(x => x.MenuId).ToList();

        public void SetMenus(IEnumerable<Guid> menuIds, IGuidGenerator guidGenerator)
        {
            Menus = menuIds
                .Distinct()
                .Select(id => new CampaignMenu(guidGenerator.Create(), id))
                .ToList();
        }

        /// <summary>
        /// Ürün-scope kontrolü: ProductVariants/Categories/Menus üçü de BOŞSA kısıtsız (tüm ürünlere
        /// uygular - "her şey %X" tipi kampanyalar için). Herhangi biri doluysa BİRLEŞİM (OR): varyant
        /// DOĞRUDAN listelenmiş OLABİLİR, VEYA kategorisi listelenmiş OLABİLİR, VEYA (variantMenuIds
        /// parametresiyle çağırandan gelen, OrderManager'ın MenuItem'dan çözdüğü) şu an atanmış olduğu
        /// menülerden biri listelenmiş OLABİLİR. "sadece Büyük boy %20" (ProductVariants) İLE "tüm
        /// Pizzalar %10" (Categories) senaryosunun İKİSİ DE bağımsız Campaign kayıtları olarak var
        /// olabilir - hangisinin kazanacağı OrderManager'daki "en iyi/tek kampanya" seçimiyle belirlenir.
        /// </summary>
        public bool IsApplicableToVariant(Guid productVariantId, Guid categoryId, IReadOnlyCollection<Guid> variantMenuIds)
        {
            var hasProductScope = ProductVariants.Any() || Categories.Any() || Menus.Any();
            if (!hasProductScope)
            {
                return true;
            }

            return ProductVariants.Any(x => x.ProductVariantId == productVariantId)
                || Categories.Any(x => x.CategoryId == categoryId)
                || Menus.Any(x => variantMenuIds.Contains(x.MenuId));
        }

        /// <summary>Menu.IsValidAt'in AYNISI (gün + saat penceresi, gece yarısı sarması dahil) + ÖNCE tarih aralığı kontrolü eklenmiş hali.</summary>
        public bool IsValidAt(DateTime at)
        {
            if (ValidFrom.HasValue && at.Date < ValidFrom.Value.Date)
            {
                return false;
            }

            if (ValidTo.HasValue && at.Date > ValidTo.Value.Date)
            {
                return false;
            }

            if ((ApplicableDays & MapDayOfWeek(at.DayOfWeek)) == 0)
            {
                return false;
            }

            if (!StartTime.HasValue)
            {
                return true;
            }

            var time = TimeOnly.FromDateTime(at);

            return StartTime.Value <= EndTime!.Value
                ? time >= StartTime.Value && time <= EndTime.Value
                : time >= StartTime.Value || time <= EndTime.Value;
        }

        private static MenuDaysOfWeek MapDayOfWeek(DayOfWeek dayOfWeek) => dayOfWeek switch
        {
            DayOfWeek.Monday => MenuDaysOfWeek.Monday,
            DayOfWeek.Tuesday => MenuDaysOfWeek.Tuesday,
            DayOfWeek.Wednesday => MenuDaysOfWeek.Wednesday,
            DayOfWeek.Thursday => MenuDaysOfWeek.Thursday,
            DayOfWeek.Friday => MenuDaysOfWeek.Friday,
            DayOfWeek.Saturday => MenuDaysOfWeek.Saturday,
            DayOfWeek.Sunday => MenuDaysOfWeek.Sunday,
            _ => MenuDaysOfWeek.None
        };
    }
}
