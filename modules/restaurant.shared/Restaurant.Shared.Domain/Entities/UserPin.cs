using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-230 - kullanıcının oturum kilidi (REST-231) için kendi belirlediği 4 haneli PIN'in
    /// hash'lenmiş hâli. IdentityUser'a extension property olarak DEĞİL, ayrı bir entity olarak
    /// tutulur: başarısız deneme sayacı sık yazılan bir alan ve her denemede Identity modülünün
    /// user satırını kilitlemek istenmiyor (bkz. Jira kararı).
    ///
    /// Kimliklendirici ilişki deseni: Id, ilgili kullanıcının Guid'i ile AYNIDIR (BranchOperationState
    /// İLE AYNI desen, bkz. REST-207) - kullanıcı başına en fazla bir satır olabilir.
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
