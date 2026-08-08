using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.StockTransferDtos
{
    public class StockTransferDto : EntityDto<Guid>
    {
        public Guid SourceOrganizationUnitId { get; set; }

        public string SourceOrganizationUnitName { get; set; }

        public Guid DestinationOrganizationUnitId { get; set; }

        public string DestinationOrganizationUnitName { get; set; }

        public string TransferNumber { get; set; }

        public int Status { get; set; }

        public DateTime? SentAt { get; set; }

        public Guid? SentByUserId { get; set; }

        public DateTime? ReceivedAt { get; set; }

        public Guid? ReceivedByUserId { get; set; }

        public string Notes { get; set; }

        public DateTime CreationTime { get; set; }

        public List<StockTransferLineDto> Lines { get; set; } = new();

        /// <summary>Lines.Sum(TransferLossAmount) - BuildDtoAsync tarafında hesaplanır.</summary>
        public decimal TotalLossAmount { get; set; }
    }
}
