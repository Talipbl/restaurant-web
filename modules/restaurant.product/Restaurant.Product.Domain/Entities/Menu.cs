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
    /// bkz. REST-184 - zaman/gün/şube/kanal bazlı ürün gruplandırması (ör. "Kahvaltı Menüsü",
    /// "Öğle Menüsü"). Tenant-geneli PAYLAŞILAN master data - ModifierGroup İLE AYNI desen (Code
    /// tenant-scoped unique). Şube/kanal geçerliliği Recipe.OrganizationUnits İLE AYNI "boş =
    /// kısıtsız, dolu = yalnızca listelenenler" felsefesiyle owned koleksiyonlarda tutulur -
    /// ModifierOptionOrganizationUnit'in AKSİNE IMultiOrganizationUnit DEĞİL, salt veri (ambient
    /// OU filtresi karmaşası yok). Hangi ProductVariant'ların bu menüde olduğu MenuItem (bağımsız
    /// aggregate, ProductModifierGroupAssignment İLE AYNI desen) üzerinden ayrıca tutulur.
    /// </summary>
    public class Menu : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public string Name { get; private set; }

        public string Code { get; private set; }

        /// <summary>null ise (EndTime de null) saat kısıtı yok - gün eşleşiyorsa gün boyu geçerli.</summary>
        public TimeOnly? StartTime { get; private set; }

        public TimeOnly? EndTime { get; private set; }

        public MenuDaysOfWeek ApplicableDays { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        /// <summary>Boş = tenant geneli (tüm şubelerde geçerli); dolu ise yalnızca listelenen şube(ler)de - bkz. IsTenantWide/IsAvailableIn.</summary>
        public List<MenuOrganizationUnit> OrganizationUnits { get; private set; }

        /// <summary>Boş = tüm kanallarda geçerli; dolu ise yalnızca listelenen kanal(lar)da - bkz. AppliesToAllChannels/IsAvailableForChannel.</summary>
        public List<MenuSalesChannel> SalesChannels { get; private set; }

        public Guid? TenantId { get; private set; }

        protected Menu()
        {
            OrganizationUnits = new List<MenuOrganizationUnit>();
            SalesChannels = new List<MenuSalesChannel>();
        }

        public Menu(
            Guid id,
            string name,
            string code,
            int displayOrder = 0
        ) : base(id)
        {
            SetName(name);
            SetCode(code);
            DisplayOrder = displayOrder;
            ApplicableDays = MenuDaysOfWeek.All;
            IsActive = true;
            OrganizationUnits = new List<MenuOrganizationUnit>();
            SalesChannels = new List<MenuSalesChannel>();
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), MenuConsts.MaxNameLength);
        }

        public void SetCode(string code)
        {
            Code = Check.NotNullOrWhiteSpace(code, nameof(code), MenuConsts.MaxCodeLength);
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

        /// <summary>start/end: ikisi de null (saat kısıtı yok) VEYA ikisi de dolu olmalı - DirectStockLink'in 3-alan-birlikte kuralıyla AYNI ruhta.</summary>
        public void SetSchedule(TimeOnly? startTime, TimeOnly? endTime, MenuDaysOfWeek applicableDays)
        {
            if (startTime.HasValue != endTime.HasValue)
            {
                throw new ArgumentException("StartTime and EndTime must both be set or both be null");
            }

            StartTime = startTime;
            EndTime = endTime;
            ApplicableDays = applicableDays;
        }

        public bool IsTenantWide => !OrganizationUnits.Any();

        public IReadOnlyList<Guid> OrganizationUnitIds => OrganizationUnits.Select(x => x.OrganizationUnitId).ToList();

        public void SetOrganizationUnits(IEnumerable<Guid> organizationUnitIds, IGuidGenerator guidGenerator)
        {
            OrganizationUnits = organizationUnitIds
                .Distinct()
                .Select(ouId => new MenuOrganizationUnit(guidGenerator.Create(), ouId))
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
                .Select(c => new MenuSalesChannel(c))
                .ToList();
        }

        public bool IsAvailableForChannel(SalesChannel channel)
        {
            return AppliesToAllChannels || SalesChannels.Any(x => x.Channel == channel);
        }

        /// <summary>
        /// Menü verilen zamanda (gün + saat penceresi) geçerli mi? Saat penceresi gece yarısını
        /// aşabilir (ör. 22:00-02:00) - bu durumda "başlangıçtan sonra VEYA bitişten önce" mantığı
        /// kullanılır.
        /// </summary>
        public bool IsValidAt(DateTime at)
        {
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
