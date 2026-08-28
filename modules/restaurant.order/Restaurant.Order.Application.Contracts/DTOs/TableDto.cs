using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Order.Dtos
{
    public class TableDto : EntityDto<Guid>
    {
        public string Number { get; set; }

        /// <summary>bkz. REST-226 - opsiyonel gruplama etiketi.</summary>
        public string? Zone { get; set; }

        public bool IsOccupied { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
