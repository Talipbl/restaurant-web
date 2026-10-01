using Restaurant.Devices.Entities;
using System;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// bkz. REST-330 - kanal durumunun TEK tanımı.
    ///
    /// <para>
    /// Öncelik: <c>Unknown → Blocked → Failed → Stale → CatchingUp → Healthy</c>. İlk tutan
    /// kural kazanır. Kuralları tek yerde tutmanın sebebi: host ve kiracı ekranı, liste ve
    /// ayrıntı aynı kanalı farklı renkte göstermemeli.
    /// </para>
    ///
    /// <para>
    /// <b>Saat:</b> bayatlık iki ölçüye bakar — bulutun raporu ALDIĞI an (bulut saati) ve
    /// kutunun bildirdiği yaş (kutunun iki okumasının farkı, yani kutu saatinin sapmasından
    /// bağımsız). Kutunun mutlak zaman damgaları gösterilir ama tek başına alarm üretmez:
    /// saati ileri kaymış bir kutu her kanalı "bayat" göstermemeli.
    /// </para>
    ///
    /// <para>
    /// <b>Tam yeniden eşitleme</b> ayrı bayraktır ve durumu en iyi ihtimalle <c>CatchingUp</c>'a
    /// çeker; "sağlıklı" ile örtülmez.
    /// </para>
    /// </summary>
    public class BranchBoxChannelHealthEvaluator : ISingletonDependency
    {
        public BranchBoxChannelEvaluation Evaluate(
            BranchBoxChannel channel,
            BranchBoxChannelHealth? health,
            BranchBoxChannelTarget? target,
            DateTime now,
            TimeSpan staleThreshold)
        {
            var evaluation = new BranchBoxChannelEvaluation
            {
                Channel = channel,
                IsDisabled = target?.IsDisabled ?? false,
                TargetVersion = target?.TargetVersion ?? health?.ServedTargetVersion,
                TargetSequence = target?.TargetSequence
            };

            if (health?.ReportedAt == null || health.CapabilityVersion <= 0 || evaluation.IsDisabled)
            {
                evaluation.State = BranchBoxChannelState.Unknown;
                return evaluation;
            }

            evaluation.FullResyncRequired = health.FullResyncRequired || RequiresFullResync(health, target);
            evaluation.SequenceLag = GetSequenceLag(health, target);

            evaluation.State = health.DeadLetterCount > 0
                ? BranchBoxChannelState.Blocked
                : health.HasError
                    ? BranchBoxChannelState.Failed
                    : IsStale(health, now, staleThreshold)
                        ? BranchBoxChannelState.Stale
                        : IsBehind(channel, health, evaluation)
                            ? BranchBoxChannelState.CatchingUp
                            : BranchBoxChannelState.Healthy;

            return evaluation;
        }

        /// <summary>
        /// Nesil farklı ya da kutu akışın tuttuğu en eski sıranın gerisinde: delta ile yetişmesi
        /// imkânsız, tam snapshot alması gerekir. Kutu henüz akışa hiç girmediyse (nesli yok)
        /// bayrak kalkmaz — ilk cursorsuz istek zaten tam snapshot'tır.
        /// </summary>
        private static bool RequiresFullResync(BranchBoxChannelHealth health, BranchBoxChannelTarget? target)
        {
            if (target?.Generation == null || health.Generation == null)
            {
                return false;
            }

            if (health.Generation != target.Generation)
            {
                return true;
            }

            return target.MinRetainedSequence.HasValue
                && (health.AppliedSequence ?? 0) + 1 < target.MinRetainedSequence.Value;
        }

        private static long? GetSequenceLag(BranchBoxChannelHealth health, BranchBoxChannelTarget? target)
        {
            if (target?.TargetSequence == null || health.AppliedSequence == null)
            {
                return null;
            }

            if (target.Generation.HasValue && health.Generation != target.Generation)
            {
                return null;
            }

            return Math.Max(0, target.TargetSequence.Value - health.AppliedSequence.Value);
        }

        private static bool IsStale(BranchBoxChannelHealth health, DateTime now, TimeSpan threshold)
        {
            var thresholdSeconds = (long)threshold.TotalSeconds;

            // Kanal raporlanmayı bıraktı: kutu heartbeat atıyor ama bu kanalı artık göndermiyor
            // ya da kutu tümden sustu. Ölçü BULUT saatidir.
            if (now - health.ReportedAt!.Value > threshold)
            {
                return true;
            }

            return health.OldestPendingAgeSeconds > thresholdSeconds
                || health.AgeSeconds > thresholdSeconds;
        }

        private static bool IsBehind(
            BranchBoxChannel channel,
            BranchBoxChannelHealth health,
            BranchBoxChannelEvaluation evaluation)
        {
            if (evaluation.FullResyncRequired || evaluation.SequenceLag > 0 || health.PendingCount > 0)
            {
                return true;
            }

            if (evaluation.TargetVersion != null
                && !string.Equals(evaluation.TargetVersion, health.AppliedVersion, StringComparison.Ordinal))
            {
                return true;
            }

            // Hiç başarıya ulaşmamış kanal "sağlıklı" değildir, yetişiyordur. Komut kuyruğu
            // bunun istisnası: satış olmayan bir gecede "son başarılı gönderim" hiç olmayabilir.
            return channel != BranchBoxChannel.StockCommands && health.LastSuccessAt == null;
        }
    }

    public class BranchBoxChannelEvaluation
    {
        public BranchBoxChannel Channel { get; set; }

        public BranchBoxChannelState State { get; set; }

        public bool IsDisabled { get; set; }

        public bool FullResyncRequired { get; set; }

        public string? TargetVersion { get; set; }

        public long? TargetSequence { get; set; }

        public long? SequenceLag { get; set; }
    }
}
