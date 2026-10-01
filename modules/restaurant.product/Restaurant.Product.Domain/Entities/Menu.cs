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
    /// Belirli zaman, gün, şube ve satış kanallarına göre ürün gruplandırmalarını temsil eder. Tenant genelinde tanımlanan paylaşımlı ana veridir.
    /// </summary>
    public class Menu : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public string Name { get; private set; }

        public string Code { get; private set; }

        /// <summary>Menünün geçerli olduğu başlangıç saati. Boş ise saat kısıtı yoktur.</summary>
        public TimeOnly? StartTime { get; private set; }

        public TimeOnly? EndTime { get; private set; }

        public MenuDaysOfWeek ApplicableDays { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        /// <summary>Menünün geçerli olduğu şubeler. Boş ise tüm şubelerde geçerlidir.</summary>
        public List<MenuOrganizationUnit> OrganizationUnits { get; private set; }

        /// <summary>Menünün geçerli olduğu satış kanalları. Boş ise tüm kanallarda geçerlidir.</summary>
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

        /// <summary>
        /// Menünün saat ve gün geçerlilik takvimini belirler. Başlangıç ve bitiş saatleri birlikte belirtilmeli ya da boş bırakılmalıdır.
        /// </summary>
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
        /// Belirtilen tarih ve saatte menünün geçerli olup olmadığını kontrol eder. Gece yarısını aşan saat pencerelerini de destekler.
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
