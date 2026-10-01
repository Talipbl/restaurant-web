using Restaurant.Devices.Rollout;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// bkz. REST-331 - sürüm, plan ve kutu hedefi üzerindeki host eylemlerinin izi.
    ///
    /// <para>
    /// Host'a aittir; <see cref="BoxTenantId"/> sahiplik değil bilgi alanıdır (tip
    /// <c>IMultiTenant</c> değil). "Bu kutuya bu sürümü kim, neden atadı" ve "plan neden durdu"
    /// soruları buradan cevaplanır. Otomatik durdurmada <c>CreatorId</c> boştur — eylemi eşik yaptı.
    /// </para>
    /// </summary>
    public class BranchBoxRolloutAuditLog : CreationAuditedEntity<Guid>
    {
        public BranchBoxRolloutOperation Operation { get; private set; }

        public Guid? ReleaseId { get; private set; }

        public Guid? RolloutPlanId { get; private set; }

        public Guid? BranchBoxId { get; private set; }

        public Guid? BoxTenantId { get; private set; }

        public string? Reason { get; private set; }

        /// <summary>Makinece okunabilir kısa ayrıntı (ör. <c>Canary→Early</c>, <c>assigned=3</c>).</summary>
        public string? Detail { get; private set; }

        protected BranchBoxRolloutAuditLog()
        {
        }

        public BranchBoxRolloutAuditLog(
            Guid id,
            BranchBoxRolloutOperation operation,
            Guid? releaseId = null,
            Guid? rolloutPlanId = null,
            Guid? branchBoxId = null,
            Guid? boxTenantId = null,
            string? reason = null,
            string? detail = null) : base(id)
        {
            Operation = operation;
            ReleaseId = releaseId;
            RolloutPlanId = rolloutPlanId;
            BranchBoxId = branchBoxId;
            BoxTenantId = boxTenantId;
            Reason = Check.Length(reason, nameof(reason), BranchBoxRolloutConsts.MaxReasonLength);
            Detail = Check.Length(detail, nameof(detail), BranchBoxRolloutConsts.MaxReasonLength);
        }
    }
}
