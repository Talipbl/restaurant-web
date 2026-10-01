using Restaurant.Products.Constants;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Şube bazında gelir merkezlerini ve istasyonları (bar, mutfak, tatlı vb.) temsil eder. Raporlama ve sipariş yönlendirme süreçlerinde kullanılır.
    /// </summary>
    public class Department : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public string Name { get; private set; }

        public bool IsActive { get; private set; }

        public int DisplayOrder { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        protected Department()
        {
        }

        public Department(Guid id, Guid organizationUnitId, string name) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SetName(name);
            IsActive = true;
            DisplayOrder = 0;
        }

        public void SetName(string name)
        {
            Name = Check.NotNullOrWhiteSpace(name, nameof(name), DepartmentConsts.MaxNameLength);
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
    }
}
