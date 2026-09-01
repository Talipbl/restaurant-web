using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Kullanıcının PIN bilgisini temsil eden varlık. Kullanıcıya ait PIN hash'ini, başarısız deneme sayısını ve son başarısız deneme zamanını içerir.
    /// </summary>
    public class UserPin : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        /// <summary>Id'nin takma adı - okunabilirlik için. Ayrı bir sütun değildir.</summary>
        public Guid UserId => Id;

        public string PinHash { get; private set; } = null!;

        public int FailedAttemptCount { get; private set; }

        public DateTime? LastFailedAttemptAt { get; private set; }

        public DateTime PinSetAt { get; private set; }

        protected UserPin()
        {
        }

        public UserPin(Guid userId, string pinHash, DateTime setAt) : base(userId)
        {
            PinHash = pinHash;
            PinSetAt = setAt;
        }

        public void ChangeHash(string newPinHash, DateTime changedAt)
        {
            PinHash = newPinHash;
            PinSetAt = changedAt;
            ResetFailedAttempts();
        }

        public void RecordFailedAttempt(DateTime attemptedAt)
        {
            FailedAttemptCount++;
            LastFailedAttemptAt = attemptedAt;
        }

        public void ResetFailedAttempts()
        {
            FailedAttemptCount = 0;
            LastFailedAttemptAt = null;
        }
    }
}
