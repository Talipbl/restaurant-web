using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// bkz. REST-330 - kanal HEDEFİNİN bulut tarafındaki kaynağı.
    ///
    /// <para>
    /// Kutunun bildirdiği hedefe güvenilmez; hedef, kanalın sahibi olan modülün kendi
    /// kaydından hesaplanır. Arayüz Devices'ta, uygulamaları Sync'te durur: bağımlılık yönü
    /// <c>Sync → Devices</c> olarak korunur. Kutuda hiçbir uygulama kayıtlı değildir; o zaman
    /// hedef bilinmez ve durum yalnız olgulardan hesaplanır.
    /// </para>
    /// </summary>
    public interface IBranchBoxChannelTargetProvider
    {
        /// <summary>
        /// Verilen kutuların hedeflerini TOPLU döner (sayfa başına tek sorgu turu). Bilmediği
        /// kanal/kutu için kayıt döndürmez.
        /// </summary>
        Task<IReadOnlyList<BranchBoxChannelTarget>> GetTargetsAsync(
            IReadOnlyCollection<BranchBoxTargetScope> boxes,
            CancellationToken cancellationToken = default);
    }

    public sealed record BranchBoxTargetScope(Guid BranchBoxId, Guid? TenantId, Guid OrganizationUnitId);

    public class BranchBoxChannelTarget
    {
        public Guid BranchBoxId { get; set; }

        public BranchBoxChannel Channel { get; set; }

        /// <summary>
        /// Kanal bu kiracıda kapalı (rollout bayrağı). Kapalı kanal kutuda hiç ilerlemez; bu bir
        /// arıza değil, dolayısıyla durum <c>Unknown</c> gösterilir.
        /// </summary>
        public bool IsDisabled { get; set; }

        public string? TargetVersion { get; set; }

        public long? TargetSequence { get; set; }

        /// <summary>Change-feed akışının nesli; kutunun nesli farklıysa tam yeniden eşitleme gerekir.</summary>
        public Guid? Generation { get; set; }

        /// <summary>Akışta hâlâ tutulan en küçük sıra; kutu bunun gerisindeyse delta ile yetişemez.</summary>
        public long? MinRetainedSequence { get; set; }
    }
}
