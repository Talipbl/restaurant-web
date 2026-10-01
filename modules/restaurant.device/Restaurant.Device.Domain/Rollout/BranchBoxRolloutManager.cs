using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Rollout
{
    /// <summary>
    /// bkz. REST-331 - yazılım rollout'unun bütün kuralları.
    ///
    /// <para>
    /// Rollout <b>filo işidir</b>: bir plan birden çok kiracının kutusuna dokunur. Bu yüzden kutu
    /// ve hedef durum okumaları kiracı/şube filtresi KAPALI yapılır ve kapsam açıkça süzülür
    /// (<see cref="BranchBoxRolloutPlan.ScopeTenantId"/>). Çağıran host yüzeyidir.
    /// </para>
    ///
    /// <para>
    /// Hedef, halka açıldığında kutunun <see cref="BranchBoxDesiredState"/> satırına yazılır.
    /// Doğrudan atanmış kutuya plan dokunmaz; plan durdurulunca kuruluma BAŞLAMAMIŞ kutuların
    /// hedefi geri çekilir, başlamış olanlara dokunulmaz (yarıda kesmek geri dönüşten tehlikelidir).
    /// </para>
    ///
    /// <para>
    /// Hedef durum yazımları hemen kaydedilir (<c>autoSave</c>): ilerleme ve eşik sayımı aynı iş
    /// biriminde LINQ sorgusuyla okunur ve kaydedilmemiş satırı görmez (bkz. CLAUDE.md →
    /// FindAsync/FirstOrDefaultAsync).
    /// </para>
    /// </summary>
    public class BranchBoxRolloutManager : DomainService
    {
        private readonly IRepository<BranchBoxRelease, Guid> _releaseRepository;
        private readonly IRepository<BranchBoxRolloutPlan, Guid> _planRepository;
        private readonly IRepository<BranchBoxDesiredState, Guid> _desiredStateRepository;
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxRolloutAuditLog, Guid> _auditRepository;
        private readonly IRepository<BranchBoxChannelHealth, Guid> _channelHealthRepository;
        private readonly IDataFilter _dataFilter;

        public BranchBoxRolloutManager(
            IRepository<BranchBoxRelease, Guid> releaseRepository,
            IRepository<BranchBoxRolloutPlan, Guid> planRepository,
            IRepository<BranchBoxDesiredState, Guid> desiredStateRepository,
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxRolloutAuditLog, Guid> auditRepository,
            IRepository<BranchBoxChannelHealth, Guid> channelHealthRepository,
            IDataFilter dataFilter)
        {
            _releaseRepository = releaseRepository;
            _planRepository = planRepository;
            _desiredStateRepository = desiredStateRepository;
            _boxRepository = boxRepository;
            _auditRepository = auditRepository;
            _channelHealthRepository = channelHealthRepository;
            _dataFilter = dataFilter;
        }

        /* ========================================
         * ASGARİ GÜVENLİ SÜRÜM (bkz. REST-331 Faz 5)
         * ======================================== */

        /// <summary>
        /// Asgari güvenli sürüm: güvenlik açısından zorunlu işaretli, geri çekilmemiş EN YÜKSEK sürüm.
        /// Ayrı bir ayar değildir — "bu sürüm zorunlu" demek zaten "altındakiler güvensiz" demektir;
        /// ikinci bir ayar ile bayrağın ayrışması, zorunlu sürümü uygulamasız bırakırdı.
        /// </summary>
        public virtual async Task<BranchBoxRelease?> GetMinimumSafeReleaseAsync()
        {
            var releases = await _releaseRepository.GetListAsync(x =>
                x.IsSecurityRequired && x.Status == BranchBoxReleaseStatus.Available);

            return releases.OrderByDescending(x => System.Version.Parse(x.Version)).FirstOrDefault();
        }

        /// <summary>
        /// Kutu kendi yazılımını güncelleyebilir mi (kabul kriteri 8). Kaynak REST-330 kanal
        /// projeksiyonudur: yazılım kanalını yetenek sürümü 1+ ile raporlamış kutu hedef çekip
        /// agent'a bırakabiliyordur. REST-331 öncesi kutu kanalı 0 ile ya da hiç raporlamaz;
        /// ona hedef atamak hiçbir zaman uygulanmayacak bir hedef yazmak olurdu.
        /// </summary>
        public virtual async Task<bool> CanSelfUpdateAsync(Guid boxId)
        {
            return (await GetSelfUpdateCapableAsync(new[] { boxId })).Contains(boxId);
        }

        /// <summary>
        /// Kutu asgari güvenli sürümün altındaysa ona hedef atar (kaynak <c>Security</c>, bakım
        /// penceresini beklemez). Senkronu KESMEZ: kutu güncellenene kadar satmaya ve veri
        /// çekmeye devam eder (kullanıcı kararı, 18 Eylül 2026).
        /// </summary>
        /// <returns>Atama yapıldıysa ya da zaten güvenli bir hedefe gidiyorsa hedef; aksi hâlde null.</returns>
        public virtual async Task<BranchBoxDesiredState?> EnforceMinimumVersionAsync(BranchBox box)
        {
            var minimum = await GetMinimumSafeReleaseAsync();
            if (minimum == null || box.ReportedVersion == null || !minimum.IsAbove(box.ReportedVersion) ||
                !box.Status.IsConnectable() || !await CanSelfUpdateAsync(box.Id))
            {
                return null;
            }

            return await WithFleetScopeAsync(async () =>
            {
                var state = await _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == box.Id);
                if (state is { HasTarget: true } && !minimum.IsNewerThan(state.TargetVersion) &&
                    await IsAvailableAsync(state.ReleaseId!.Value))
                {
                    // Zaten asgari sürüme ya da üstüne gidiyor (plan ya da önceki güvenlik ataması).
                    return state;
                }

                var target = await ChooseSecurityTargetAsync(minimum, box.ReportedVersion);
                if (target == null)
                {
                    // Uyumlu bir yükseltme yolu yok (paket aralığı dışında): uyum raporunda görünür.
                    return null;
                }

                if (state == null)
                {
                    state = new BranchBoxDesiredState(GuidGenerator.Create(), box, Clock.Now);
                    state.Assign(target, BranchBoxDesiredStateSource.Security, null, null, Clock.Now);
                    await _desiredStateRepository.InsertAsync(state, autoSave: true);
                }
                else
                {
                    state.Assign(target, BranchBoxDesiredStateSource.Security, null, null, Clock.Now);
                    await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                }

                await AuditAsync(BranchBoxRolloutOperation.SecurityAssigned, releaseId: target.Id, box: box,
                    detail: $"current={box.ReportedVersion}; minimum={minimum.Version}; target={target.Version}; " +
                            $"sequence={state.Sequence}");

                return state;
            });
        }

        /// <summary>Bütün filoya asgari sürümü uygular; bir sürüm zorunlu işaretlendiğinde çağrılır.</summary>
        /// <returns>Güvenli hedefe giden kutu sayısı.</returns>
        public virtual async Task<int> EnforceMinimumVersionForFleetAsync()
        {
            var boxes = await WithFleetScopeAsync(() => _boxRepository.GetListAsync());
            var enforced = 0;

            foreach (var box in boxes.Where(x => x.Status.IsConnectable()))
            {
                if (await EnforceMinimumVersionAsync(box) != null)
                {
                    enforced++;
                }
            }

            return enforced;
        }

        /// <summary>
        /// Asgari güvenli sürümün altında kalan kutular ve durumları (görünürlük; kabul kriteri 8).
        /// Sürümü bilinmeyen kutu da listededir: hiç heartbeat atmamış kutunun güvenli olduğu varsayılmaz.
        /// </summary>
        public virtual async Task<BranchBoxRolloutCompliance> GetComplianceAsync()
        {
            var minimum = await GetMinimumSafeReleaseAsync();
            if (minimum == null)
            {
                return new BranchBoxRolloutCompliance(null, []);
            }

            return await WithFleetScopeAsync(async () =>
            {
                var boxes = (await _boxRepository.GetListAsync())
                    .Where(x => x.Status.IsConnectable() && minimum.IsAbove(x.ReportedVersion))
                    .OrderBy(x => x.Name)
                    .ToList();
                var boxIds = boxes.Select(x => x.Id).ToList();
                var capable = await GetSelfUpdateCapableAsync(boxIds);
                var states = (await _desiredStateRepository.GetListAsync(x => boxIds.Contains(x.BranchBoxId)))
                    .ToDictionary(x => x.BranchBoxId);

                return new BranchBoxRolloutCompliance(
                    minimum.Version,
                    boxes.Select(box =>
                    {
                        states.TryGetValue(box.Id, out var state);
                        return new BranchBoxComplianceItem(
                            box.Id, box.TenantId, box.Name, box.ReportedVersion, capable.Contains(box.Id),
                            state?.TargetVersion, state?.Source, state?.ReportedState, state?.ReportedErrorCode);
                    }).ToList());
            });
        }

        private async Task<BranchBoxRelease?> ChooseSecurityTargetAsync(BranchBoxRelease minimum, string currentVersion)
        {
            // Asgari sürümün kendisi tercih edilir (kanıtlanmış güvenlik düzeltmesi); uyumlu değilse
            // asgari sürümün üstündeki EN DÜŞÜK uyumlu sürüm — canary'deki en yeni sürüm değil.
            var candidates = await _releaseRepository.GetListAsync(x => x.Status == BranchBoxReleaseStatus.Available);

            return candidates
                .Where(x => !minimum.IsNewerThan(x.Version) && x.CanUpgradeFrom(currentVersion))
                .OrderBy(x => System.Version.Parse(x.Version))
                .FirstOrDefault();
        }

        private async Task<bool> IsAvailableAsync(Guid releaseId) =>
            (await _releaseRepository.FindAsync(releaseId))?.Status == BranchBoxReleaseStatus.Available;

        private Task<HashSet<Guid>> GetSelfUpdateCapableAsync(IReadOnlyCollection<Guid> boxIds) =>
            WithFleetScopeAsync(async () =>
            {
                var rows = await _channelHealthRepository.GetListAsync(x =>
                    boxIds.Contains(x.BranchBoxId) &&
                    x.Channel == BranchBoxChannel.SoftwareRollout &&
                    x.CapabilityVersion >= 1 &&
                    x.ReportedAt != null);

                return rows.Select(x => x.BranchBoxId).ToHashSet();
            });

        private async Task EnsureNotBelowMinimumAsync(BranchBoxRelease release)
        {
            var minimum = await GetMinimumSafeReleaseAsync();
            if (minimum != null && minimum.IsNewerThan(release.Version))
            {
                throw new BusinessException(DevicesErrorCodes.RolloutBelowMinimumVersion)
                    .WithData("Version", release.Version)
                    .WithData("MinimumVersion", minimum.Version);
            }
        }

        /* ========================================
         * SÜRÜMLER
         * ======================================== */

        /// <summary>
        /// Doğrulanmış paketten sürüm kaydı açar. İmza/hash doğrulaması çağıranın işidir
        /// (uygulama katmanı paketi okur); burada yalnız sürümün tekilliği ve alanlar sınanır.
        /// </summary>
        public virtual async Task<BranchBoxRelease> RegisterReleaseAsync(
            BranchBoxReleaseRegistration registration,
            bool isSecurityRequired,
            string? notes)
        {
            if (await _releaseRepository.AnyAsync(x => x.Version == registration.Version))
            {
                throw new BusinessException(DevicesErrorCodes.RolloutReleaseVersionExists)
                    .WithData("Version", registration.Version);
            }

            var release = new BranchBoxRelease(
                GuidGenerator.Create(),
                registration.Version,
                registration.PackageId,
                registration.RuntimeIdentifier,
                registration.MinimumCurrentVersion,
                registration.MaximumCurrentVersion,
                registration.TargetSchemaVersion,
                registration.PayloadSha256,
                registration.PackageSha256,
                registration.PackageSizeBytes,
                registration.SigningKeyId,
                registration.PublishedAt,
                registration.MinimumSyncProtocolVersion,
                registration.ManifestJson,
                registration.BlobName,
                isSecurityRequired,
                notes);

            await _releaseRepository.InsertAsync(release, autoSave: true);
            await AuditAsync(BranchBoxRolloutOperation.ReleaseRegistered, releaseId: release.Id,
                detail: $"version={release.Version}; security={isSecurityRequired}");

            // bkz. REST-331 Faz 5 - zorunlu sürüm yüklendiği anda asgari sürüm yükselir. Politika
            // zaten açıksa yeni (zorunlu olmayan) sürüm de filoyu yeniden taratır: asgari pakete
            // uyumsuz kalmış bir kutu için ilk uyumlu yükseltme yolu tam da bu sürüm olabilir.
            if (isSecurityRequired || await GetMinimumSafeReleaseAsync() != null)
            {
                await EnforceMinimumVersionForFleetAsync();
            }

            return release;
        }

        /// <summary>
        /// Sürümü geri çeker: yeni atama yapılamaz, sürümü dağıtan planlar durur/iptal olur ve
        /// kuruluma başlamamış kutuların hedefi geri çekilir. Kurulmuş kutular o sürümde kalır —
        /// geri çekmek otomatik eski sürüme dönüş DEĞİLDİR.
        /// </summary>
        public virtual async Task WithdrawReleaseAsync(Guid releaseId, string reason)
        {
            EnsureReason(reason);
            var release = await _releaseRepository.GetAsync(releaseId);
            release.Withdraw();
            await _releaseRepository.UpdateAsync(release);

            foreach (var plan in await _planRepository.GetListAsync(x => x.ReleaseId == releaseId))
            {
                if (plan.IsFinished || plan.Status == BranchBoxRolloutStatus.Halted)
                {
                    continue;
                }

                if (plan.Status == BranchBoxRolloutStatus.Draft)
                {
                    plan.Cancel(Clock.Now);
                    await AuditAsync(BranchBoxRolloutOperation.PlanCancelled, plan: plan, reason: reason);
                }
                else
                {
                    plan.Halt(reason, Clock.Now);
                    await AuditAsync(BranchBoxRolloutOperation.PlanHalted, plan: plan, reason: reason);
                }

                await _planRepository.UpdateAsync(plan);
            }

            await WithFleetScopeAsync(async () =>
            {
                var pending = await _desiredStateRepository.GetListAsync(x => x.ReleaseId == releaseId);
                foreach (var state in pending.Where(x => !x.HasStartedApplying))
                {
                    state.Clear(Clock.Now);
                    await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                }
            });

            await AuditAsync(BranchBoxRolloutOperation.ReleaseWithdrawn, releaseId: releaseId, reason: reason);
        }

        /// <summary>
        /// Sürümü güvenlik açısından zorunlu işaretler (ya da kaldırır). Bekleyen hedeflere de
        /// yansır: kutu bir sonraki çekişte bakım penceresini beklemeden uygulayabilir.
        /// </summary>
        public virtual async Task SetReleaseSecurityRequiredAsync(Guid releaseId, bool isSecurityRequired, string reason)
        {
            EnsureReason(reason);
            var release = await _releaseRepository.GetAsync(releaseId);
            release.SetSecurityRequired(isSecurityRequired);

            // Hemen kaydedilir: asgari güvenli sürüm aşağıda SORGUYLA okunuyor ve kaydedilmemiş
            // bayrağı görmez — filo taraması eski asgari sürümle yapılırdı.
            await _releaseRepository.UpdateAsync(release, autoSave: true);

            await WithFleetScopeAsync(async () =>
            {
                foreach (var state in await _desiredStateRepository.GetListAsync(x => x.ReleaseId == releaseId))
                {
                    state.RefreshSecurityRequirement(release, Clock.Now);
                    await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                }
            });

            // bkz. REST-331 Faz 5 - asgari sürüm yükseldi: altındaki kutular hemen hedef alır
            // (kutunun bir sonraki çekişini beklemek, pencere dışı güvenlik atamasını geciktirirdi).
            var enforced = isSecurityRequired ? await EnforceMinimumVersionForFleetAsync() : 0;

            await AuditAsync(BranchBoxRolloutOperation.ReleaseSecurityFlagChanged, releaseId: releaseId,
                reason: reason, detail: $"security={isSecurityRequired}; enforced={enforced}");
        }

        /* ========================================
         * PLANLAR
         * ======================================== */

        /// <summary>
        /// Plan açar. Kapsamı çakışan sonuçlanmamış başka plan varsa reddedilir: aynı kutuya iki
        /// planın sırayla farklı hedef yazması, hangi sürümün "doğru" olduğunu belirsizleştirirdi.
        /// </summary>
        public virtual async Task<BranchBoxRolloutPlan> CreatePlanAsync(
            string name,
            Guid releaseId,
            Guid? scopeTenantId,
            int failureThresholdPercent,
            DateTime? applyDeadline)
        {
            var release = await _releaseRepository.GetAsync(releaseId);
            await EnsureNotBelowMinimumAsync(release);
            await EnsureNoOverlappingPlanAsync(scopeTenantId, exceptPlanId: null);

            var plan = new BranchBoxRolloutPlan(
                GuidGenerator.Create(), name, release, scopeTenantId, failureThresholdPercent, applyDeadline);
            await _planRepository.InsertAsync(plan, autoSave: true);
            await AuditAsync(BranchBoxRolloutOperation.PlanCreated, plan: plan,
                detail: $"version={plan.TargetVersion}; scope={scopeTenantId?.ToString() ?? "all"}");

            return plan;
        }

        public virtual async Task<BranchBoxRolloutProgress> StartPlanAsync(Guid planId)
        {
            var plan = await _planRepository.GetAsync(planId);
            var release = await GetAssignableReleaseAsync(plan.ReleaseId);
            await EnsureNoOverlappingPlanAsync(plan.ScopeTenantId, exceptPlanId: plan.Id);

            plan.Start(Clock.Now);
            await _planRepository.UpdateAsync(plan);
            var materialized = await MaterializeAsync(plan, release);
            await AuditAsync(BranchBoxRolloutOperation.PlanStarted, plan: plan, detail: materialized.ToString());

            return await GetProgressAsync(plan, materialized);
        }

        /// <summary>
        /// Sonraki halkayı açar. Önce eşik değerlendirilir: aşılmışsa plan durur ve halka
        /// AÇILMAZ — eşiğin bütün anlamı sonraki halkayı korumaktır.
        /// </summary>
        public virtual async Task<BranchBoxRolloutProgress> AdvancePlanAsync(Guid planId)
        {
            var plan = await _planRepository.GetAsync(planId);

            if (await HaltIfThresholdExceededAsync(plan))
            {
                return await GetProgressAsync(plan);
            }

            var previousRing = plan.CurrentRing;
            var opened = plan.Advance(Clock.Now);
            await _planRepository.UpdateAsync(plan);

            if (!opened)
            {
                await AuditAsync(BranchBoxRolloutOperation.PlanCompleted, plan: plan);
                return await GetProgressAsync(plan);
            }

            var release = await GetAssignableReleaseAsync(plan.ReleaseId);
            var materialized = await MaterializeAsync(plan, release);
            await AuditAsync(BranchBoxRolloutOperation.PlanAdvanced, plan: plan,
                detail: $"{previousRing}->{plan.CurrentRing}; {materialized}");

            return await GetProgressAsync(plan, materialized);
        }

        public virtual async Task PausePlanAsync(Guid planId, string? reason)
        {
            var plan = await _planRepository.GetAsync(planId);
            plan.Pause();
            await _planRepository.UpdateAsync(plan);
            await AuditAsync(BranchBoxRolloutOperation.PlanPaused, plan: plan, reason: reason);
        }

        /// <summary>
        /// Duraklatılmış ya da durdurulmuş planı sürdürür ve açık halkaları yeniden hedefler
        /// (durdurmada geri çekilen kutular yeni sırayla hedef alır). Durdurulmuş planı sürdürmek
        /// eşiği bilerek aşmaktır; gerekçe zorunludur.
        /// </summary>
        public virtual async Task<BranchBoxRolloutProgress> ResumePlanAsync(Guid planId, string reason)
        {
            EnsureReason(reason);
            var plan = await _planRepository.GetAsync(planId);
            var release = await GetAssignableReleaseAsync(plan.ReleaseId);

            plan.Resume();
            await _planRepository.UpdateAsync(plan);
            var materialized = await MaterializeAsync(plan, release);
            await AuditAsync(BranchBoxRolloutOperation.PlanResumed, plan: plan, reason: reason,
                detail: materialized.ToString());

            return await GetProgressAsync(plan, materialized);
        }

        public virtual async Task CancelPlanAsync(Guid planId, string reason)
        {
            EnsureReason(reason);
            var plan = await _planRepository.GetAsync(planId);
            plan.Cancel(Clock.Now);
            await _planRepository.UpdateAsync(plan);
            var withdrawn = await WithdrawNotStartedAsync(plan);
            await AuditAsync(BranchBoxRolloutOperation.PlanCancelled, plan: plan, reason: reason,
                detail: $"withdrawn={withdrawn}");
        }

        /// <summary>
        /// Eşiği değerlendirir; aşılmışsa planı durdurur. Kutu raporu geldikçe (Faz 2) ve halka
        /// ilerletilmeden önce çağrılır.
        /// </summary>
        /// <returns>Plan bu çağrıda durdurulduysa true.</returns>
        public virtual async Task<bool> EvaluatePlanAsync(Guid planId)
        {
            return await HaltIfThresholdExceededAsync(await _planRepository.GetAsync(planId));
        }

        public virtual async Task<BranchBoxRolloutProgress> GetProgressAsync(Guid planId)
        {
            return await GetProgressAsync(await _planRepository.GetAsync(planId));
        }

        /* ========================================
         * KUTU BAZINDA
         * ======================================== */

        /// <summary>
        /// Hedefi doğrudan bu kutuya atar (kabul kriteri 1). Planlar doğrudan atanmış kutuya
        /// dokunmaz; plana geri vermek için atama temizlenir.
        /// </summary>
        public virtual async Task<BranchBoxDesiredState> AssignDirectAsync(
            Guid boxId,
            Guid releaseId,
            DateTime? applyDeadline,
            string reason)
        {
            EnsureReason(reason);
            var release = await GetAssignableReleaseAsync(releaseId);

            return await WithFleetScopeAsync(async () =>
            {
                var box = await GetConnectableBoxAsync(boxId);

                // bkz. REST-331 Faz 5 - güvenli hata (kabul kriteri 8): kendini güncelleyemeyen
                // kutuya yazılan hedef hiçbir zaman uygulanmaz.
                if (!await CanSelfUpdateAsync(box.Id))
                {
                    throw new BusinessException(DevicesErrorCodes.RolloutBoxCannotSelfUpdate)
                        .WithData("BoxId", box.Id);
                }

                await EnsureNotBelowMinimumAsync(release);

                if (!release.CanUpgradeFrom(box.ReportedVersion))
                {
                    throw new BusinessException(DevicesErrorCodes.RolloutIncompatibleBox)
                        .WithData("CurrentVersion", box.ReportedVersion ?? "-")
                        .WithData("TargetVersion", release.Version);
                }

                var state = await _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == box.Id);
                if (state == null)
                {
                    state = new BranchBoxDesiredState(GuidGenerator.Create(), box, Clock.Now);
                    state.Assign(release, BranchBoxDesiredStateSource.Direct, null, applyDeadline, Clock.Now);
                    await _desiredStateRepository.InsertAsync(state, autoSave: true);
                }
                else
                {
                    state.Assign(release, BranchBoxDesiredStateSource.Direct, null, applyDeadline, Clock.Now);
                    await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                }
                await AuditAsync(BranchBoxRolloutOperation.DirectAssigned, releaseId: release.Id, box: box,
                    reason: reason, detail: $"version={release.Version}; sequence={state.Sequence}");

                return state;
            });
        }

        public virtual async Task ClearAssignmentAsync(Guid boxId, string reason)
        {
            EnsureReason(reason);

            await WithFleetScopeAsync(async () =>
            {
                var box = await _boxRepository.GetAsync(boxId);
                var state = await _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == boxId);
                if (state == null || !state.HasTarget)
                {
                    return;
                }

                var previous = state.TargetVersion;
                state.Clear(Clock.Now);
                await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                await AuditAsync(BranchBoxRolloutOperation.AssignmentCleared, box: box, reason: reason,
                    detail: $"version={previous}; sequence={state.Sequence}");
            });
        }

        /// <summary>
        /// bkz. REST-331 Faz 2 - kutunun hedef için bildirdiği durumu kaydeder.
        ///
        /// <para>
        /// Rapor yalnız kutunun GÜNCEL teslimatına (sıra) aitse işlenir; geri çekilmiş hedefin geç
        /// gelen raporu yok sayılır. Sonuç raporları (sağlıklı / geri alındı / başarısız /
        /// engellendi) denetime yazılır ve hedef bir plana aitse eşik o an değerlendirilir — plan,
        /// host ekrana bakmadan durabilmeli.
        /// </para>
        /// </summary>
        /// <returns>Rapor kabul edildiyse true.</returns>
        public virtual async Task<bool> RecordBoxReportAsync(
            BranchBox box,
            long sequence,
            BranchBoxSoftwareUpdateState state,
            string? errorCode)
        {
            var desired = await WithFleetScopeAsync(() =>
                _desiredStateRepository.FirstOrDefaultAsync(x => x.BranchBoxId == box.Id));

            if (desired == null)
            {
                return false;
            }

            var previous = desired.ReportedState;
            if (!desired.RecordReport(sequence, state, errorCode, Clock.Now))
            {
                return false;
            }

            await WithFleetScopeAsync(() => _desiredStateRepository.UpdateAsync(desired, autoSave: true));

            if (previous == state || !IsOutcome(state))
            {
                return true;
            }

            await AuditAsync(BranchBoxRolloutOperation.BoxOutcomeReported, releaseId: desired.ReleaseId, box: box,
                detail: $"version={desired.TargetVersion}; state={state}; code={desired.ReportedErrorCode ?? "-"}; " +
                        $"sequence={sequence}");

            if (desired.RolloutPlanId.HasValue && desired.IsFailure)
            {
                await EvaluatePlanAsync(desired.RolloutPlanId.Value);
            }

            return true;
        }

        private static bool IsOutcome(BranchBoxSoftwareUpdateState state) =>
            state is BranchBoxSoftwareUpdateState.Healthy
                or BranchBoxSoftwareUpdateState.RolledBack
                or BranchBoxSoftwareUpdateState.Failed
                or BranchBoxSoftwareUpdateState.Blocked;

        /// <summary>
        /// Kutunun halkasını değiştirir. Koşan plan bu kutuyu bir sonraki halka açılışında ya da
        /// sürdürmede hedefler; halka değişikliği tek başına hedef yazmaz.
        /// </summary>
        public virtual async Task SetRingAsync(Guid boxId, BranchBoxRing ring)
        {
            await WithFleetScopeAsync(async () =>
            {
                var box = await _boxRepository.GetAsync(boxId);
                var previous = box.Ring;
                box.SetRing(ring);
                await _boxRepository.UpdateAsync(box);
                await AuditAsync(BranchBoxRolloutOperation.RingChanged, box: box, detail: $"{previous}->{ring}");
            });
        }

        /* ========================================
         * YARDIMCILAR
         * ======================================== */

        /// <summary>
        /// Planın açık halkalarındaki (<c>Ring &lt;= CurrentRing</c>) uygun kutulara hedef yazar.
        /// İdempotent: zaten bu planın hedefini taşıyan kutuya yeniden yazmaz (sıra artmaz).
        /// </summary>
        private async Task<BranchBoxRolloutMaterialization> MaterializeAsync(
            BranchBoxRolloutPlan plan,
            BranchBoxRelease release)
        {
            var result = new BranchBoxRolloutMaterialization();

            await WithFleetScopeAsync(async () =>
            {
                var ring = plan.CurrentRing!.Value;
                var scopeTenantId = plan.ScopeTenantId;
                var candidates = await _boxRepository.GetListAsync(x =>
                    (scopeTenantId == null || x.TenantId == scopeTenantId) &&
                    x.Ring <= ring);
                var boxes = candidates.Where(x => x.Status.IsConnectable()).ToList();
                var boxIds = boxes.Select(x => x.Id).ToList();
                var states = (await _desiredStateRepository.GetListAsync(x => boxIds.Contains(x.BranchBoxId)))
                    .ToDictionary(x => x.BranchBoxId);
                var capable = await GetSelfUpdateCapableAsync(boxIds);

                foreach (var box in boxes)
                {
                    states.TryGetValue(box.Id, out var state);

                    // Güvenlik ataması plandan önce gelir; yalnız DAHA YENİ bir sürüm onu geçebilir.
                    if (state?.IsDirect == true ||
                        state?.IsSecurity == true && !release.IsNewerThan(state.TargetVersion))
                    {
                        result.SkippedDirect++;
                        continue;
                    }

                    if (!capable.Contains(box.Id))
                    {
                        result.SkippedNoAgent++;
                        continue;
                    }

                    if (state?.RolloutPlanId == plan.Id && state.HasTarget)
                    {
                        result.AlreadyAssigned++;
                        continue;
                    }

                    if (release.IsSameVersion(box.ReportedVersion))
                    {
                        result.AlreadyCurrent++;
                        continue;
                    }

                    if (!release.CanUpgradeFrom(box.ReportedVersion))
                    {
                        result.SkippedIncompatible++;
                        continue;
                    }

                    if (state == null)
                    {
                        state = new BranchBoxDesiredState(GuidGenerator.Create(), box, Clock.Now);
                        state.Assign(release, BranchBoxDesiredStateSource.Rollout, plan.Id, plan.ApplyDeadline, Clock.Now);
                        await _desiredStateRepository.InsertAsync(state, autoSave: true);
                    }
                    else
                    {
                        state.Assign(release, BranchBoxDesiredStateSource.Rollout, plan.Id, plan.ApplyDeadline, Clock.Now);
                        await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                    }

                    result.Assigned++;
                }
            });

            return result;
        }

        private async Task<bool> HaltIfThresholdExceededAsync(BranchBoxRolloutPlan plan)
        {
            if (plan.Status is not (BranchBoxRolloutStatus.Running or BranchBoxRolloutStatus.Paused))
            {
                return false;
            }

            var progress = await GetProgressAsync(plan);
            if (!plan.ExceedsFailureThreshold(progress.Assigned, progress.Failed))
            {
                return false;
            }

            var reason = $"Başarısızlık eşiği aşıldı: {progress.Failed}/{progress.Assigned} (eşik %{plan.FailureThresholdPercent})";
            plan.Halt(reason, Clock.Now);
            await _planRepository.UpdateAsync(plan);
            var withdrawn = await WithdrawNotStartedAsync(plan);
            await AuditAsync(BranchBoxRolloutOperation.PlanHalted, plan: plan, reason: reason,
                detail: $"automatic; withdrawn={withdrawn}");

            return true;
        }

        private async Task<int> WithdrawNotStartedAsync(BranchBoxRolloutPlan plan)
        {
            return await WithFleetScopeAsync(async () =>
            {
                var withdrawn = 0;
                foreach (var state in await _desiredStateRepository.GetListAsync(x => x.RolloutPlanId == plan.Id))
                {
                    if (state.HasStartedApplying)
                    {
                        continue;
                    }

                    state.Clear(Clock.Now);
                    await _desiredStateRepository.UpdateAsync(state, autoSave: true);
                    withdrawn++;
                }

                return withdrawn;
            });
        }

        private async Task<BranchBoxRolloutProgress> GetProgressAsync(
            BranchBoxRolloutPlan plan,
            BranchBoxRolloutMaterialization? lastMaterialization = null)
        {
            var states = await WithFleetScopeAsync(() =>
                _desiredStateRepository.GetListAsync(x => x.RolloutPlanId == plan.Id));

            return new BranchBoxRolloutProgress(
                plan.Id,
                plan.Status,
                plan.CurrentRing,
                Assigned: states.Count,
                Pending: states.Count(x => !x.HasStartedApplying && !x.IsFailure),
                Applying: states.Count(x => x.ReportedState == BranchBoxSoftwareUpdateState.Applying),
                Healthy: states.Count(x => x.ReportedState == BranchBoxSoftwareUpdateState.Healthy),
                Failed: states.Count(x => x.IsFailure),
                LastMaterialization: lastMaterialization);
        }

        private async Task EnsureNoOverlappingPlanAsync(Guid? scopeTenantId, Guid? exceptPlanId)
        {
            var open = await _planRepository.GetListAsync(x =>
                x.Status != BranchBoxRolloutStatus.Completed &&
                x.Status != BranchBoxRolloutStatus.Cancelled);

            var overlapping = open.FirstOrDefault(x => x.Id != exceptPlanId && x.Overlaps(scopeTenantId));
            if (overlapping != null)
            {
                throw new BusinessException(DevicesErrorCodes.RolloutOverlappingPlan)
                    .WithData("PlanName", overlapping.Name);
            }
        }

        private async Task<BranchBoxRelease> GetAssignableReleaseAsync(Guid releaseId)
        {
            var release = await _releaseRepository.GetAsync(releaseId);
            release.EnsureAssignable();
            return release;
        }

        private async Task<BranchBox> GetConnectableBoxAsync(Guid boxId)
        {
            var box = await _boxRepository.GetAsync(boxId);
            if (!box.Status.IsConnectable())
            {
                throw new BusinessException(DevicesErrorCodes.BranchBoxNotConnectable)
                    .WithData("BoxId", box.Id)
                    .WithData("Status", box.Status.ToString());
            }

            return box;
        }

        private async Task WithFleetScopeAsync(Func<Task> action)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                await action();
            }
        }

        private async Task<T> WithFleetScopeAsync<T>(Func<Task<T>> action)
        {
            using (_dataFilter.Disable<IMultiTenant>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await action();
            }
        }

        private Task AuditAsync(
            BranchBoxRolloutOperation operation,
            Guid? releaseId = null,
            BranchBoxRolloutPlan? plan = null,
            BranchBox? box = null,
            string? reason = null,
            string? detail = null)
        {
            return _auditRepository.InsertAsync(new BranchBoxRolloutAuditLog(
                GuidGenerator.Create(),
                operation,
                releaseId ?? plan?.ReleaseId,
                plan?.Id,
                box?.Id,
                box?.TenantId,
                reason,
                detail));
        }

        private static void EnsureReason(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessException(DevicesErrorCodes.RolloutReasonRequired);
            }
        }
    }

    /// <summary>Doğrulanmış paketin manifestinden sürüm kaydına geçen alanlar.</summary>
    public sealed record BranchBoxReleaseRegistration(
        string Version,
        string PackageId,
        string RuntimeIdentifier,
        string? MinimumCurrentVersion,
        string? MaximumCurrentVersion,
        string TargetSchemaVersion,
        string PayloadSha256,
        string PackageSha256,
        long PackageSizeBytes,
        string SigningKeyId,
        DateTime PublishedAt,
        string? MinimumSyncProtocolVersion,
        string ManifestJson,
        string BlobName);

    /// <summary>Bir halka açılışında kaç kutunun hedef aldığı ve neden atlandığı.</summary>
    public sealed class BranchBoxRolloutMaterialization
    {
        public int Assigned { get; set; }

        public int AlreadyAssigned { get; set; }

        public int AlreadyCurrent { get; set; }

        public int SkippedDirect { get; set; }

        /// <summary>Sürümü bilinmeyen ya da paket aralığı dışındaki kutular (kabul kriteri 8).</summary>
        public int SkippedIncompatible { get; set; }

        /// <summary>bkz. REST-331 Faz 5 - yazılımını kendisi güncelleyemeyen (REST-331 öncesi) kutular.</summary>
        public int SkippedNoAgent { get; set; }

        public override string ToString() =>
            $"assigned={Assigned}; already={AlreadyAssigned}; current={AlreadyCurrent}; " +
            $"direct={SkippedDirect}; incompatible={SkippedIncompatible}; noagent={SkippedNoAgent}";
    }

    /// <summary>bkz. REST-331 Faz 5 - asgari güvenli sürümün altındaki kutular.</summary>
    public sealed record BranchBoxRolloutCompliance(
        string? MinimumSafeVersion,
        IReadOnlyList<BranchBoxComplianceItem> Boxes);

    public sealed record BranchBoxComplianceItem(
        Guid BranchBoxId,
        Guid? TenantId,
        string Name,
        string? ReportedVersion,
        bool CanSelfUpdate,
        string? TargetVersion,
        BranchBoxDesiredStateSource? TargetSource,
        BranchBoxSoftwareUpdateState? ReportedState,
        string? ReportedErrorCode);

    public sealed record BranchBoxRolloutProgress(
        Guid PlanId,
        BranchBoxRolloutStatus Status,
        BranchBoxRing? CurrentRing,
        int Assigned,
        int Pending,
        int Applying,
        int Healthy,
        int Failed,
        BranchBoxRolloutMaterialization? LastMaterialization);
}
