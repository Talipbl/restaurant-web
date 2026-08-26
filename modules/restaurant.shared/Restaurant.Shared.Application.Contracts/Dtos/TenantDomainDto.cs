using System;
using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Dtos
{
    public class TenantDomainDto
    {
        public Guid Id { get; set; }

        public Guid TenantId { get; set; }

        public string Hostname { get; set; } = string.Empty;

        public bool IsPrimary { get; set; }

        public TenantDomainStatus Status { get; set; }

        public DateTime? VerifiedAt { get; set; }

        public DateTime? LastCheckedAt { get; set; }

        public DateTime CreationTime { get; set; }

        /// <summary>host admin'e gösterilecek TXT kaydı adı.</summary>
        public string TxtRecordName { get; set; } = string.Empty;

        /// <summary>host admin'e gösterilecek TXT kaydı adı.</summary>
        public string TxtRecordValue { get; set; } = string.Empty;
    }
}
