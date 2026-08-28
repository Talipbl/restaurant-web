using System;
using Restaurant.Shared.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Parola değişikliklerinin değişmez denetim kaydı. "Kim kimin parolasını, ne zaman, nereden
    /// sıfırladı" sorusunu cevaplar - ABP'nin kendi audit log'u <c>Password</c> alanını
    /// <c>[DisableAuditing]</c> ile dışladığından bu bilgi başka HİÇBİR yerde tutulmuyor.
    ///
    /// SessionLockAuditLog (REST-234) İLE AYNI desen: append-only, olay başına bir satır, Id
    /// ilişkili bir kavrama bağlı değil. FARKI: burada iki ayrı kullanıcı vardır - eylemi YAPAN
    /// (<see cref="ActorUserId"/>) ve parolası DEĞİŞEN (<see cref="TargetUserId"/>). Kendi
    /// parolasını değiştiren kullanıcıda ikisi aynıdır; bu bilinçli olarak tek alana
    /// sadeleştirilmez - aksi halde "admin sıfırladı" ile "kendi değiştirdi" sorgu seviyesinde
    /// ayırt edilemezdi.
    /// </summary>
    public class UserSecurityAuditLog : CreationAuditedEntity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        /// <summary>Eylemi yapan kullanıcı. Kendi parolasını değiştirende <see cref="TargetUserId"/> ile aynıdır.</summary>
        public Guid ActorUserId { get; private set; }

        /// <summary>Parolası değişen kullanıcı.</summary>
        public Guid TargetUserId { get; private set; }

        public UserSecurityEventType EventType { get; private set; }

        /// <summary>SessionLockAuditLog.IpAddress İLE AYNI gerekçe - "hangi terminal"e en yakın yaklaşık cevap.</summary>
        public string? IpAddress { get; private set; }

        protected UserSecurityAuditLog()
        {
        }

        public UserSecurityAuditLog(
            Guid id,
            Guid actorUserId,
            Guid targetUserId,
            UserSecurityEventType eventType,
            string? ipAddress) : base(id)
        {
            ActorUserId = actorUserId;
            TargetUserId = targetUserId;
            EventType = eventType;
            IpAddress = ipAddress;
        }
    }
}
