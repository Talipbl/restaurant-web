using Restaurant.Devices.Entities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Settings;

namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// bkz. REST-330 - kanal sağlığı projeksiyonunun yazma ve değerlendirme kuralları.
    ///
    /// <para>
    /// <b>Yazma</b> heartbeat'le aynı iş biriminde yapılır ve idempotenttir: aynı rapor iki kez
    /// gelirse satır aynı kalır, geçmiş yalnız KOŞUL değişince (hata kodu, blokaj, yeniden
    /// eşitleme) yazılır. <b>Değerlendirme</b> okuma anında yapılır; hedef ve eşik o an okunur.
    /// </para>
    ///
    /// <para>
    /// Filtreler çağıranın sorumluluğundadır: host yüzeyi kiracı filtresini kapatır, kiracı
    /// yüzeyi açık bırakır. Buradaki sorgular kutu kimliğiyle daraltıldığı için ikisinde de
    /// yalnız verilen kutuların satırları okunur.
    /// </para>
    /// </summary>
    public class BranchBoxChannelHealthManager : DomainService
    {
        private static readonly BranchBoxChannel[] KnownChannels = Enum.GetValues<BranchBoxChannel>();

        private readonly IRepository<BranchBoxChannelHealth, Guid> _healthRepository;
        private readonly IRepository<BranchBoxChannelHealthHistory, Guid> _historyRepository;
        private readonly IEnumerable<IBranchBoxChannelTargetProvider> _targetProviders;
        private readonly BranchBoxChannelHealthEvaluator _evaluator;
        private readonly ISettingProvider _settingProvider;

        public BranchBoxChannelHealthManager(
            IRepository<BranchBoxChannelHealth, Guid> healthRepository,
            IRepository<BranchBoxChannelHealthHistory, Guid> historyRepository,
            IEnumerable<IBranchBoxChannelTargetProvider> targetProviders,
            BranchBoxChannelHealthEvaluator evaluator,
            ISettingProvider settingProvider)
        {
            _healthRepository = healthRepository;
            _historyRepository = historyRepository;
            _targetProviders = targetProviders;
            _evaluator = evaluator;
            _settingProvider = settingProvider;
        }

        /// <summary>
        /// Heartbeat'in kanal raporlarını projeksiyona yazar. v2 raporu yoksa (eski kutu ya da
        /// raporsuz v2) düz alanlardan türetilir — eski kutunun heartbeat'i de kabul edilir ve
        /// ekranı besler (kabul kriteri: legacy heartbeat).
        /// </summary>
        public virtual async Task RecordHeartbeatAsync(
            BranchBox box,
            int protocolVersion,
            IReadOnlyCollection<BranchBoxChannelReport>? reports)
        {
            var effective = protocolVersion >= BranchBoxChannelHealthConsts.HeartbeatProtocolVersion && reports != null
                ? Normalize(reports)
                : BranchBoxLegacyChannelReports.FromBox(box);

            await ApplyAsync(box, effective, Clock.Now);
        }

        /// <summary>
        /// Mevcut kaydın düz alanlarından projeksiyonu doldurur. <b>İdempotent:</b> kutunun zaten
        /// kanal satırı varsa hiçbir şey yapmaz; hiç heartbeat almamış kutu için de yazmaz
        /// ("bilgi yok" satır açmayı gerektirmez).
        /// </summary>
        /// <returns>Satır yazıldıysa true.</returns>
        public virtual async Task<bool> BackfillFromLegacyAsync(BranchBox box)
        {
            if (!box.LastSeenAt.HasValue)
            {
                return false;
            }

            using (CurrentTenant.Change(box.TenantId))
            {
                if (await _healthRepository.AnyAsync(x => x.BranchBoxId == box.Id))
                {
                    return false;
                }
            }

            // Alım zamanı olarak kutunun son görüldüğü an kullanılır, "şimdi" değil: aksi hâlde
            // haftalardır susan bir kutu backfill anında taze raporlanmış görünürdü.
            await ApplyAsync(box, BranchBoxLegacyChannelReports.FromBox(box), box.LastSeenAt.Value);
            return true;
        }

        /// <summary>
        /// Ayna kanalda bulutun kutuya sunduğu içeriğin özetini hedef olarak kaydeder. Özet
        /// değişmediyse yazmaz: kutu her turda sorar, her turda satır güncellemek gereksiz yazma olurdu.
        /// </summary>
        /// <remarks>
        /// bkz. REST-331 - <paramref name="version"/> <c>null</c> ise hedef TEMİZLENİR: yazılım
        /// kanalında hedef geri çekilebilir ve eski hedef kalırsa kutu sonsuza dek "yetişiyor"
        /// görünürdü. Ayna kanallar (yapılandırma, tanım) her zaman dolu özet gönderir.
        /// </remarks>
        public virtual async Task RecordServedTargetAsync(BranchBox box, BranchBoxChannel channel, string? version)
        {
            if (version != null && string.IsNullOrWhiteSpace(version))
            {
                return;
            }

            using (CurrentTenant.Change(box.TenantId))
            {
                var health = await _healthRepository.FirstOrDefaultAsync(
                    x => x.BranchBoxId == box.Id && x.Channel == channel);

                if (version == null)
                {
                    if (health?.ServedTargetVersion != null)
                    {
                        health.ClearServedTarget(Clock.Now);
                        await _healthRepository.UpdateAsync(health);
                    }

                    return;
                }

                if (health == null)
                {
                    health = new BranchBoxChannelHealth(
                        GuidGenerator.Create(), box.TenantId, box.OrganizationUnitId, box.Id, channel);
                    health.RecordServedTarget(version, Clock.Now);
                    await _healthRepository.InsertAsync(health);
                    return;
                }

                if (string.Equals(health.ServedTargetVersion, version, StringComparison.Ordinal))
                {
                    return;
                }

                health.RecordServedTarget(version, Clock.Now);
                await _healthRepository.UpdateAsync(health);
            }
        }

        /// <summary>
        /// Verilen kutuların BÜTÜN bilinen kanallarını değerlendirir. Raporu olmayan kanal da
        /// listede yer alır (<c>Unknown</c>): ekranın "bu kanal hiç raporlanmıyor" diyebilmesi için.
        /// </summary>
        public virtual async Task<IReadOnlyDictionary<Guid, IReadOnlyList<BranchBoxChannelHealthView>>> EvaluateAsync(
            IReadOnlyCollection<BranchBox> boxes,
            CancellationToken cancellationToken = default)
        {
            var result = new Dictionary<Guid, IReadOnlyList<BranchBoxChannelHealthView>>();
            if (boxes.Count == 0)
            {
                return result;
            }

            var boxIds = boxes.Select(x => x.Id).ToList();
            var rows = await _healthRepository.GetListAsync(
                x => boxIds.Contains(x.BranchBoxId), cancellationToken: cancellationToken);
            var rowLookup = rows.ToDictionary(x => (x.BranchBoxId, x.Channel));

            var targets = await GetTargetsAsync(boxes, cancellationToken);
            var thresholds = new Dictionary<Guid?, IReadOnlyDictionary<BranchBoxChannel, TimeSpan>>();
            var now = Clock.Now;

            foreach (var box in boxes)
            {
                if (!thresholds.TryGetValue(box.TenantId, out var tenantThresholds))
                {
                    tenantThresholds = await GetStaleThresholdsAsync(box.TenantId);
                    thresholds[box.TenantId] = tenantThresholds;
                }

                var views = new List<BranchBoxChannelHealthView>(KnownChannels.Length);
                foreach (var channel in KnownChannels)
                {
                    rowLookup.TryGetValue((box.Id, channel), out var health);
                    targets.TryGetValue((box.Id, channel), out var target);

                    views.Add(new BranchBoxChannelHealthView(
                        channel,
                        health,
                        _evaluator.Evaluate(channel, health, target, now, tenantThresholds[channel])));
                }

                result[box.Id] = views;
            }

            return result;
        }

        public virtual async Task<bool> IsEnabledAsync(Guid? tenantId)
        {
            using (CurrentTenant.Change(tenantId))
            {
                return await _settingProvider.IsTrueAsync(DevicesSettings.ChannelHealthEnabled);
            }
        }

        private async Task ApplyAsync(BranchBox box, IReadOnlyList<BranchBoxChannelReport> reports, DateTime now)
        {
            using (CurrentTenant.Change(box.TenantId))
            {
                var existing = await _healthRepository.GetListAsync(x => x.BranchBoxId == box.Id);
                var byChannel = existing.ToDictionary(x => x.Channel);

                foreach (var report in reports)
                {
                    var isNew = !byChannel.TryGetValue(report.Channel, out var health);
                    health ??= new BranchBoxChannelHealth(
                        GuidGenerator.Create(), box.TenantId, box.OrganizationUnitId, box.Id, report.Channel);

                    var conditionChanged = health.ApplyReport(report, now, out var previousErrorCode);

                    if (isNew)
                    {
                        await _healthRepository.InsertAsync(health);
                        byChannel[report.Channel] = health;
                    }
                    else
                    {
                        await _healthRepository.UpdateAsync(health);
                    }

                    if (conditionChanged)
                    {
                        await AppendHistoryAsync(health, previousErrorCode, now);
                    }
                }
            }
        }

        /// <summary>
        /// Geçmişi kutu + kanal başına sınırlı tutar: yeni kayıttan ÖNCE budanır ki eklenenle
        /// birlikte tavan aşılmasın (kaydedilmemiş satır sorguda görünmez).
        /// </summary>
        private async Task AppendHistoryAsync(BranchBoxChannelHealth health, string? previousErrorCode, DateTime now)
        {
            var query = await _historyRepository.GetQueryableAsync();
            var overflow = await AsyncExecuter.ToListAsync(query
                .Where(x => x.BranchBoxId == health.BranchBoxId && x.Channel == health.Channel)
                .OrderByDescending(x => x.OccurredAt)
                .Skip(BranchBoxChannelHealthConsts.MaxHistoryPerChannel - 1)
                .Select(x => x.Id));

            if (overflow.Count > 0)
            {
                await _historyRepository.DeleteManyAsync(overflow);
            }

            await _historyRepository.InsertAsync(
                new BranchBoxChannelHealthHistory(GuidGenerator.Create(), health, previousErrorCode, now));
        }

        private async Task<Dictionary<(Guid, BranchBoxChannel), BranchBoxChannelTarget>> GetTargetsAsync(
            IReadOnlyCollection<BranchBox> boxes,
            CancellationToken cancellationToken)
        {
            var scopes = boxes
                .Select(x => new BranchBoxTargetScope(x.Id, x.TenantId, x.OrganizationUnitId))
                .ToList();
            var targets = new Dictionary<(Guid, BranchBoxChannel), BranchBoxChannelTarget>();

            foreach (var provider in _targetProviders)
            {
                foreach (var target in await provider.GetTargetsAsync(scopes, cancellationToken))
                {
                    targets.TryAdd((target.BranchBoxId, target.Channel), target);
                }
            }

            return targets;
        }

        private async Task<IReadOnlyDictionary<BranchBoxChannel, TimeSpan>> GetStaleThresholdsAsync(Guid? tenantId)
        {
            var thresholds = new Dictionary<BranchBoxChannel, TimeSpan>();

            using (CurrentTenant.Change(tenantId))
            {
                foreach (var channel in KnownChannels)
                {
                    var value = await _settingProvider.GetOrNullAsync(DevicesSettings.ChannelStaleThresholdMinutes(channel));
                    var minutes = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                                  && parsed > 0
                        ? parsed
                        : DevicesSettingDefinitionProvider.DefaultStaleThresholdMinutes[channel];

                    thresholds[channel] = TimeSpan.FromMinutes(minutes);
                }
            }

            return thresholds;
        }

        /// <summary>
        /// Tanınmayan kanal (daha yeni sürüm kutu) reddedilmez, yok sayılır; aynı kanal iki kez
        /// gelirse sonuncusu geçerlidir. Heartbeat bir doğrulama noktası değil: raporu reddetmek
        /// kutuyu bulutun gözünde sessizce çevrimdışı yapardı.
        /// </summary>
        private static IReadOnlyList<BranchBoxChannelReport> Normalize(IReadOnlyCollection<BranchBoxChannelReport> reports)
        {
            return reports
                .Where(x => x != null && Enum.IsDefined(x.Channel))
                .GroupBy(x => x.Channel)
                .Select(x => x.Last())
                .Take(BranchBoxChannelHealthConsts.MaxChannelCount)
                .ToList();
        }
    }

    public sealed record BranchBoxChannelHealthView(
        BranchBoxChannel Channel,
        BranchBoxChannelHealth? Health,
        BranchBoxChannelEvaluation Evaluation);
}
