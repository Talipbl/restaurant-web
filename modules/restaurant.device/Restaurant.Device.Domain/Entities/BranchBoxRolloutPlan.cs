using Restaurant.Devices.Rollout;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// bkz. REST-331 - bir sürümün filoya halka halka dağıtımı.
    ///
    /// <para>
    /// Halkalar küçükten büyüğe açılır (<see cref="BranchBoxRing"/>). İlerletme host'un kararıdır;
    /// DURDURMA ise otomatiktir: açılmış halkalarda başarısızlık oranı eşiğe ulaşınca plan
    /// <see cref="BranchBoxRolloutStatus.Halted"/> olur ve sonraki halka açılamaz (kabul kriteri 6).
    /// Otomatik ilerletme bilinçli olarak yok: "canary sağlıklı" kararı sayıdan çok bağlam ister
    /// (hangi şube, hangi saatte, satış oldu mu) ve yanlış otomatik ilerleme bütün filoyu vurur.
    /// </para>
    ///
    /// <para>
    /// Plan host'a aittir. <see cref="ScopeTenantId"/> KAPSAMDIR, sahiplik değil: <c>null</c>
    /// bütün kiracılar demektir. Bu yüzden tip <c>IMultiTenant</c> değildir — olsaydı ABP planı
    /// kiracı filtresine sokar ve host'un tüm-filo planını görünmez yapardı.
    /// </para>
    /// </summary>
    public class BranchBoxRolloutPlan : FullAuditedAggregateRoot<Guid>
    {
        public string Name { get; private set; } = null!;

        public Guid ReleaseId { get; private set; }

        public string TargetVersion { get; private set; } = null!;

        public Guid? ScopeTenantId { get; private set; }

        public BranchBoxRolloutStatus Status { get; private set; }

        /// <summary>Açık olan EN BÜYÜK halka; plan başlamadıysa null. Bu halka ve altındakiler hedeflenir.</summary>
        public BranchBoxRing? CurrentRing { get; private set; }

        /// <summary>Açılmış halkalarda başarısız/geri alınmış kutuların yüzde eşiği.</summary>
        public int FailureThresholdPercent { get; private set; }

        /// <summary>Kutuya iletilen son uygulama zamanı; bakım penceresi bu tarihten sonra beklenmez.</summary>
        public DateTime? ApplyDeadline { get; private set; }

        public DateTime? StartedAt { get; private set; }

        public DateTime? FinishedAt { get; private set; }

        public DateTime? HaltedAt { get; private set; }

        public string? HaltReason { get; private set; }

        protected BranchBoxRolloutPlan()
        {
        }

        public BranchBoxRolloutPlan(
            Guid id,
            string name,
            BranchBoxRelease release,
            Guid? scopeTenantId,
            int failureThresholdPercent,
            DateTime? applyDeadline) : base(id)
        {
            release.EnsureAssignable();

            if (failureThresholdPercent is < 1 or > 100)
            {
                throw new BusinessException(DevicesErrorCodes.RolloutInvalidThreshold)
                    .WithData("Value", failureThresholdPercent);
            }

            Name = Check.NotNullOrWhiteSpace(name, nameof(name), BranchBoxConsts.MaxNameLength);
            ReleaseId = release.Id;
            TargetVersion = release.Version;
            ScopeTenantId = scopeTenantId;
            FailureThresholdPercent = failureThresholdPercent;
            ApplyDeadline = applyDeadline;
            Status = BranchBoxRolloutStatus.Draft;
        }

        public bool IsFinished =>
            Status is BranchBoxRolloutStatus.Completed or BranchBoxRolloutStatus.Cancelled;

        /// <summary>Hedef durum yazılabilir mi: yalnız koşan plan kutulara hedef atar.</summary>
        public bool IsAssigning => Status == BranchBoxRolloutStatus.Running;

        public bool Overlaps(Guid? scopeTenantId) =>
            ScopeTenantId == null || scopeTenantId == null || ScopeTenantId == scopeTenantId;

        public void Start(DateTime now)
        {
            EnsureStatus(BranchBoxRolloutStatus.Draft);
            Status = BranchBoxRolloutStatus.Running;
            CurrentRing = BranchBoxRing.Canary;
            StartedAt = now;
        }

        /// <summary>
        /// Sonraki halkayı açar; son halkadaysa planı tamamlar. Durdurulmuş plan ilerletilemez —
        /// önce gerekçeyle devam ettirilmeli (bkz. <see cref="Resume"/>).
        /// </summary>
        /// <returns>Yeni halka açıldıysa true; plan tamamlandıysa false.</returns>
        public bool Advance(DateTime now)
        {
            EnsureStatus(BranchBoxRolloutStatus.Running);

            if (CurrentRing == BranchBoxRing.General)
            {
                Status = BranchBoxRolloutStatus.Completed;
                FinishedAt = now;
                return false;
            }

            CurrentRing = CurrentRing + 1;
            return true;
        }

        public void Pause()
        {
            EnsureStatus(BranchBoxRolloutStatus.Running);
            Status = BranchBoxRolloutStatus.Paused;
        }

        /// <summary>
        /// Duraklatılmış ya da DURDURULMUŞ planı sürdürür. Durdurmayı eşik tetiklediği için
        /// sürdürmek bilinçli bir karardır; gerekçe denetim kaydına yazılır (çağıran).
        /// </summary>
        public void Resume()
        {
            if (Status is not (BranchBoxRolloutStatus.Paused or BranchBoxRolloutStatus.Halted))
            {
                throw InvalidTransition();
            }

            Status = BranchBoxRolloutStatus.Running;
            HaltedAt = null;
            HaltReason = null;
        }

        public void Halt(string reason, DateTime now)
        {
            if (Status is not (BranchBoxRolloutStatus.Running or BranchBoxRolloutStatus.Paused))
            {
                throw InvalidTransition();
            }

            Status = BranchBoxRolloutStatus.Halted;
            HaltedAt = now;
            HaltReason = Check.NotNullOrWhiteSpace(reason, nameof(reason), BranchBoxRolloutConsts.MaxReasonLength);
        }

        public void Cancel(DateTime now)
        {
            if (IsFinished)
            {
                throw InvalidTransition();
            }

            Status = BranchBoxRolloutStatus.Cancelled;
            FinishedAt = now;
        }

        /// <summary>
        /// Eşik aşıldı mı. Tek başarısızlık, oran eşiğin altında olsa bile durdurmaz — canary
        /// halkası tek kutuysa oran %100'dür ve zaten durdurur; büyük halkada tek arıza
        /// planı durdurmamalı.
        /// </summary>
        public bool ExceedsFailureThreshold(int assignedCount, int failedCount) =>
            assignedCount > 0 && failedCount > 0 && failedCount * 100 >= FailureThresholdPercent * assignedCount;

        private void EnsureStatus(BranchBoxRolloutStatus expected)
        {
            if (Status != expected)
            {
                throw InvalidTransition();
            }
        }

        private BusinessException InvalidTransition() =>
            new BusinessException(DevicesErrorCodes.RolloutInvalidTransition)
                .WithData("Status", Status.ToString());
    }
}
