using System;

namespace Restaurant.Order.Dtos
{
    /// <summary>Açık adisyon listesi; ANLIK görünüm olduğundan (bkz. Jira) tarih aralığı YOKTUR.</summary>
    public class GetOpenOrdersInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public Guid? TableId { get; set; }

        public Guid? OpenedByUserId { get; set; }

        /// <summary>ServiceType enum değeri.</summary>
        public int? ServiceType { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int? SalesChannel { get; set; }
    }
}
