using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-281 - kutunun ilk provizyonunda kullanılan **tek kullanımlık** enrollment token'ı.
    ///
    /// Token'ın kendisi saklanmaz, yalnızca hash'i (<see cref="TokenHash"/>). Düz metin yalnızca
    /// üretildiği anda bir kez gösterilir; veritabanını okuyabilen birinin sahadaki bir kutuyu
    /// provizyonlayabilmesi, provizyonun anlamını ortadan kaldırırdı.
    ///
    /// Token hem <b>tek kullanımlıktır</b> hem <b>süresi doludur</b>: ikisi ayrı korumalardır.
    /// Tek kullanımlık olması, sızan bir token'ın ikinci bir kutuyu provizyonlamasını engeller;
    /// süre sınırı ise hiç kullanılmamış ve unutulmuş bir token'ın süresiz açık kapı kalmasını.
    /// </summary>
    public class SiteControllerEnrollmentToken : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; set; }

        public Guid SiteControllerBoxId { get; private set; }

        public string TokenHash { get; private set; }

        public DateTime ExpiresAt { get; private set; }

        public DateTime? UsedAt { get; private set; }

        protected SiteControllerEnrollmentToken() { }

        public SiteControllerEnrollmentToken(
            Guid id,
            Guid siteControllerBoxId,
            string tokenHash,
            DateTime expiresAt
        ) : base(id)
        {
            SiteControllerBoxId = siteControllerBoxId;
            TokenHash = Check.NotNullOrWhiteSpace(tokenHash, nameof(tokenHash));
            ExpiresAt = expiresAt;
        }

        public bool IsUsable(DateTime now) => UsedAt == null && ExpiresAt > now;

        public void MarkUsed(DateTime now)
        {
            if (UsedAt != null)
            {
                throw new BusinessException(SharedErrorCodes.EnrollmentTokenAlreadyUsed)
                    .WithData("TokenId", Id);
            }

            if (ExpiresAt <= now)
            {
                throw new BusinessException(SharedErrorCodes.EnrollmentTokenExpired)
                    .WithData("TokenId", Id)
                    .WithData("ExpiresAt", ExpiresAt);
            }

            UsedAt = now;
        }
    }
}
