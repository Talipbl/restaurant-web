using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Devices.Entities
{
    /// <summary>
    /// Kutunun ilk provizyonunda kullanılan **tek kullanımlık** enrollment token'ı.
    ///
    /// Token'ın kendisi saklanmaz, yalnızca hash'i (<see cref="TokenHash"/>). Düz metin yalnızca
    /// üretildiği anda bir kez gösterilir; veritabanını okuyabilen birinin sahadaki bir kutuyu
    /// provizyonlayabilmesi, provizyonun anlamını ortadan kaldırırdı.
    ///
    /// Token hem <b>tek kullanımlıktır</b> hem <b>süresi doludur</b>: ikisi ayrı korumalardır.
    /// Tek kullanımlık olması, sızan bir token'ın ikinci bir kutuyu provizyonlamasını engeller;
    /// süre sınırı ise hiç kullanılmamış ve unutulmuş bir token'ın süresiz açık kapı kalmasını.
    /// </summary>
    public class BranchBoxEnrollmentToken : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; set; }

        public Guid BranchBoxId { get; private set; }

        public string TokenHash { get; private set; }

        public DateTime ExpiresAt { get; private set; }

        public DateTime? UsedAt { get; private set; }

        protected BranchBoxEnrollmentToken() { }

        public BranchBoxEnrollmentToken(
            Guid id,
            Guid branchBoxId,
            string tokenHash,
            DateTime expiresAt
        ) : base(id)
        {
            BranchBoxId = branchBoxId;
            TokenHash = Check.NotNullOrWhiteSpace(tokenHash, nameof(tokenHash));
            ExpiresAt = expiresAt;
        }

        public bool IsUsable(DateTime now) => UsedAt == null && ExpiresAt > now;

        /// <summary>
        /// Token'ı hemen geçersiz kılar: bitiş zamanı "şimdi" olur, enrollment "süresi dolmuş"
        /// hatası alır. Süresi zaten geçmiş token'a dokunulmaz.
        /// </summary>
        public void Expire(DateTime now)
        {
            if (ExpiresAt > now)
            {
                ExpiresAt = now;
            }
        }

        public void MarkUsed(DateTime now)
        {
            if (UsedAt != null)
            {
                throw new BusinessException(DevicesErrorCodes.EnrollmentTokenAlreadyUsed)
                    .WithData("TokenId", Id);
            }

            if (ExpiresAt <= now)
            {
                throw new BusinessException(DevicesErrorCodes.EnrollmentTokenExpired)
                    .WithData("TokenId", Id)
                    .WithData("ExpiresAt", ExpiresAt);
            }

            UsedAt = now;
        }
    }
}
