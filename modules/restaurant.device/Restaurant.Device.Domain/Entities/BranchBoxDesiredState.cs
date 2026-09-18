using Restaurant.Devices.Rollout;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// bkz. REST-331 - bir kutunun yazılım HEDEF durumu; kutu başına tek satır.
    ///
    /// <para>
    /// <b>Komut değil durum:</b> kutu bu satırı çeker (Faz 2), bulut kutuya bir şey itmez. Her
    /// değişiklikte <see cref="Sequence"/> artar; kutu elindeki sıradan küçük ya da eşit bir
    /// hedefi yok sayar. Böylece aynı teslimatın tekrarı ikinci kurulum üretmez (kabul kriteri 9)
    /// ve eski bir yanıtın yeniden oynatılması kutuyu geri götüremez.
    /// </para>
    ///
    /// <para>
    /// Planlar hedefi bu satıra YAZAR (materyalize eder); okuma anında hesaplanmaz. Sebep: kutunun
    /// neyi, hangi sırayla, kimin kararıyla aldığı denetlenebilir kalmalı ve plan durdurulduğunda
    /// "henüz başlamamış" kutular tek tek geri çekilebilmeli.
    /// </para>
    /// </summary>
    public class BranchBoxDesiredState : AggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid BranchBoxId { get; private set; }

        /// <summary>Monoton artan teslimat sırası; ilk atamada 1.</summary>
        public long Sequence { get; private set; }

        /// <summary>Hedeflenen sürüm; <c>null</c> "hedef yok, olduğun yerde kal" demektir.</summary>
        public Guid? ReleaseId { get; private set; }

        public string? TargetVersion { get; private set; }

        public BranchBoxDesiredStateSource? Source { get; private set; }

        public Guid? RolloutPlanId { get; private set; }

        public bool IsSecurityRequired { get; private set; }

        public DateTime? ApplyDeadline { get; private set; }

        public DateTime ChangedAt { get; private set; }

        /* ----------------------------------------
         * Kutunun bu hedef için bildirdiği sonuç (Faz 2). Yeni hedefle sıfırlanır.
         * ---------------------------------------- */

        public BranchBoxSoftwareUpdateState? ReportedState { get; private set; }

        public string? ReportedErrorCode { get; private set; }

        public DateTime? ReportedAt { get; private set; }

        protected BranchBoxDesiredState()
        {
        }

        public BranchBoxDesiredState(Guid id, BranchBox box, DateTime now) : base(id)
        {
            TenantId = box.TenantId;
            OrganizationUnitId = box.OrganizationUnitId;
            BranchBoxId = box.Id;
            ChangedAt = now;
        }

        public bool HasTarget => ReleaseId.HasValue;

        public bool IsDirect => Source == BranchBoxDesiredStateSource.Direct;

        /// <summary>bkz. REST-331 Faz 5 - hedefi bulut asgari güvenli sürüm için kendisi atadı.</summary>
        public bool IsSecurity => Source == BranchBoxDesiredStateSource.Security;

        /// <summary>Kutu kuruluma başladı mı. Durdurulan plan başlamış kurulumu geri ÇEKMEZ; yarıda kesmek daha tehlikelidir.</summary>
        public bool HasStartedApplying =>
            ReportedState is BranchBoxSoftwareUpdateState.Applying
                or BranchBoxSoftwareUpdateState.Healthy
                or BranchBoxSoftwareUpdateState.RolledBack
                or BranchBoxSoftwareUpdateState.Failed;

        /// <summary>Plan eşiği için başarısız sayılan sonuçlar.</summary>
        public bool IsFailure =>
            ReportedState is BranchBoxSoftwareUpdateState.RolledBack
                or BranchBoxSoftwareUpdateState.Failed
                or BranchBoxSoftwareUpdateState.Blocked;

        public void Assign(
            BranchBoxRelease release,
            BranchBoxDesiredStateSource source,
            Guid? rolloutPlanId,
            DateTime? applyDeadline,
            DateTime now)
        {
            release.EnsureAssignable();

            ReleaseId = release.Id;
            TargetVersion = release.Version;
            Source = source;
            RolloutPlanId = source == BranchBoxDesiredStateSource.Rollout
                ? Check.NotNull(rolloutPlanId, nameof(rolloutPlanId))
                : null;
            // Güvenlik kaynaklı hedef her zaman zorunludur: asgari sürüme çıkmak için seçilen paket
            // kendisi zorunlu işaretli olmasa bile (daha yeni bir sürüm) bakım penceresi beklenmez.
            IsSecurityRequired = release.IsSecurityRequired || source == BranchBoxDesiredStateSource.Security;
            ApplyDeadline = applyDeadline;
            Advance(now);
        }

        /// <summary>Hedefi geri çeker. Kutu kurulu sürümünde kalır; eski sürüme DÖNMEZ.</summary>
        public void Clear(DateTime now)
        {
            if (!HasTarget)
            {
                return;
            }

            ReleaseId = null;
            TargetVersion = null;
            Source = null;
            RolloutPlanId = null;
            IsSecurityRequired = false;
            ApplyDeadline = null;
            Advance(now);
        }

        /// <summary>
        /// Sürüm sonradan "güvenlik açısından zorunlu" işaretlendiyse bekleyen hedefe de yansır.
        /// Sıra artar: kutunun bakım penceresi kararını değiştiren bir değişikliktir.
        /// </summary>
        public void RefreshSecurityRequirement(BranchBoxRelease release, DateTime now)
        {
            // Güvenlik kaynaklı hedefin zorunluluğu sürümün bayrağından gelmez; kaldırılamaz.
            if (ReleaseId != release.Id || IsSecurity || IsSecurityRequired == release.IsSecurityRequired)
            {
                return;
            }

            IsSecurityRequired = release.IsSecurityRequired;
            Sequence++;
            ChangedAt = now;
        }

        /// <summary>
        /// Kutunun sonucunu kaydeder. Rapor ESKİ bir teslimata aitse (sıra tutmuyor) yok sayılır:
        /// geri çekilmiş bir hedefin geç gelen "başarısız" raporu yeni planın eşiğini bozmamalı.
        /// </summary>
        /// <returns>Rapor uygulandıysa true.</returns>
        public bool RecordReport(long sequence, BranchBoxSoftwareUpdateState state, string? errorCode, DateTime now)
        {
            if (sequence != Sequence || !HasTarget)
            {
                return false;
            }

            ReportedState = state;
            ReportedErrorCode = string.IsNullOrWhiteSpace(errorCode)
                ? null
                : errorCode.Length <= BranchBoxRolloutConsts.MaxErrorCodeLength
                    ? errorCode
                    : errorCode[..BranchBoxRolloutConsts.MaxErrorCodeLength];
            ReportedAt = now;
            return true;
        }

        private void Advance(DateTime now)
        {
            Sequence++;
            ChangedAt = now;
            ReportedState = null;
            ReportedErrorCode = null;
            ReportedAt = null;
        }
    }
}
