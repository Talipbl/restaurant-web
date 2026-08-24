using System;

namespace Restaurant.Shared.Dtos
{
    public class SessionLockAuditLogDto
    {
        public Guid Id { get; set; }

        public Guid UserId { get; set; }

        public string? UserName { get; set; }

        public Guid? OrganizationUnitId { get; set; }

        public string? OrganizationUnitDisplayName { get; set; }

        /// <summary>bkz. Restaurant.Shared.Enums.SessionLockEventType: 1=Locked, 2=Unlocked, 3=FailedPinAttempt.</summary>
        public int EventType { get; set; }

        public string? IpAddress { get; set; }

        public DateTime OccurredAt { get; set; }
    }
}
