using Restaurant.Devices.Enums;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// Şubenin yazma otoritesini değiştiren (ya da değiştirmeye çalışan) operasyonların denetim izi.
    ///
    /// <para>
    /// <b>Neden ABP'nin istek denetim kaydı yetmiyor:</b> o, isteği kaydeder; hangi ŞUBENİN
    /// sahipliğinin neden değişmediğini şube ve kutu kırılımında sorgulanabilir kılmaz.
    /// </para>
    ///
    /// <para>
    /// <b>Kayıt kendi iş biriminde yazılır</b> (bkz. <c>BranchBoxLifecycleAuditor</c>): reddedilen
    /// deneme istisna atar ve çağıranın iş birimine yazılan satır geri alınırdı (<c>docs/pitfalls.md</c>
    /// → "İş birimi, transaction ve arka plan işleri").
    /// </para>
    ///
    /// <para>
    /// <b>Sır yazılmaz:</b> ne enrollment token'ı ne kimlik sırrı ne de hash'leri. Kayıt yalnız
    /// operasyonu, sonucunu, hata kodunu ve insanın yazdığı gerekçeyi taşır.
    /// </para>
    /// </summary>
    public class BranchBoxLifecycleAuditLog : CreationAuditedEntity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        /// <summary>
        /// Operasyonun hedeflediği şube. <see cref="Restaurant.Shared.Organizations.IMultiOrganizationUnit"/>
        /// bilinçli olarak uygulanmaz: denetim izi şubeler arası bir yönetim görünümüdür ve şube
        /// filtresi uygulanırsa "hangi şubede ne oldu" sorusu şube şube dolaşmadan cevaplanamazdı.
        /// </summary>
        public Guid OrganizationUnitId { get; private set; }

        public Guid BranchBoxId { get; private set; }

        public BranchBoxLifecycleOperation Operation { get; private set; }

        public bool IsSuccessful { get; private set; }

        /// <summary>Reddedilme sebebinin hata kodu; başarılı denemede <c>null</c>.</summary>
        public string? FailureCode { get; private set; }

        /// <summary>
        /// İnsanın yazdığı gerekçe. İptal yollarında zorunludur — "neden kapattık" sorusunun
        /// tek kaynağı budur.
        /// </summary>
        public string? Reason { get; private set; }

        /// <summary>
        /// Eylemi HANGİ TARAFIN yaptığı: host mu, kiracı mı.
        ///
        /// <para>
        /// <c>CreatorId</c>'den çıkarılamaz: host ve kiracı kullanıcıları aynı kullanıcı
        /// tablosunda yaşar ve kaydı okurken "bu kullanıcı o an host muydu" sorusunu cevaplayacak
        /// bir şey kalmaz. Denetimin en çok sorulan sorusu ise tam da budur — "dükkânı kim
        /// kapattı, biz mi platform mu".
        /// </para>
        /// </summary>
        public BranchBoxActorSide ActorSide { get; private set; }

        /// <summary>Eylemin dayandığı kiracı onayı; onaysız yollarda null.</summary>
        public Guid? CutoverAuthorizationId { get; private set; }

        /// <summary>Eylemin dayandığı başlangıç paketi; ilgisiz yollarda null.</summary>
        public Guid? BootstrapPackageId { get; private set; }

        protected BranchBoxLifecycleAuditLog()
        {
        }

        /// <param name="creatorId">
        /// Yalnız kendiliğinden aktivasyonda verilir: eylemi makine yapar ama kaydın kişisi geçişi
        /// başlatan host kullanıcısıdır (<see cref="ActorSide"/> = <c>Machine</c>). Dolu
        /// <c>CreatorId</c>'yi ABP ezmez; boşsa oturumdaki kullanıcıdan doldurur.
        /// </param>
        public BranchBoxLifecycleAuditLog(
            Guid id,
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            BranchBoxLifecycleOperation operation,
            bool isSuccessful,
            string? failureCode,
            string? reason,
            BranchBoxActorSide actorSide = BranchBoxActorSide.Tenant,
            Guid? cutoverAuthorizationId = null,
            Guid? bootstrapPackageId = null,
            Guid? creatorId = null) : base(id)
        {
            CreatorId = creatorId;
            TenantId = tenantId;
            OrganizationUnitId = organizationUnitId;
            BranchBoxId = branchBoxId;
            Operation = operation;
            IsSuccessful = isSuccessful;
            FailureCode = Truncate(failureCode, BranchBoxLifecycleAuditLogConsts.MaxFailureCodeLength);
            Reason = Truncate(reason, BranchBoxLifecycleAuditLogConsts.MaxReasonLength);
            ActorSide = actorSide;
            CutoverAuthorizationId = cutoverAuthorizationId;
            BootstrapPackageId = bootstrapPackageId;
        }

        private static string? Truncate(string? value, int maximumLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return value.Length <= maximumLength ? value : value[..maximumLength];
        }
    }

    public static class BranchBoxLifecycleAuditLogConsts
    {
        public const int MaxFailureCodeLength = 128;

        public const int MaxReasonLength = 512;
    }
}
