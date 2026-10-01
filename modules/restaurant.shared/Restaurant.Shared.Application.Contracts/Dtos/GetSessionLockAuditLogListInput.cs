using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Dtos
{
    public class GetSessionLockAuditLogListInput : PagedAndSortedResultRequestDto
    {
        public Guid? OrganizationUnitId { get; set; }

        public Guid? UserId { get; set; }

        /// <summary>bkz. Restaurant.Shared.Enums.SessionLockEventType (Domain katmanı) - Application.Contracts oraya bağımlı olmadığı için int olarak alınır.</summary>
        public int? EventType { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
