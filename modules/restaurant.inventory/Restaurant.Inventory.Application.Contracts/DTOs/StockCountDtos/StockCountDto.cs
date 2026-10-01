using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    public class StockCountDto : EntityDto<Guid>
    {
        public string CountNumber { get; set; }

        /// <summary>bkz. StockCountStatus (1=Taslak, 2=Sayımda, 3=Onaylandı, 4=İptal).</summary>
        public int Status { get; set; }

        public bool IsFullCount { get; set; }

        public DateTime? SnapshotTime { get; set; }

        public string? Notes { get; set; }

        public Guid? ApprovedByUserId { get; set; }

        public DateTime? ApprovedAt { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public List<StockCountLineDto> Lines { get; set; } = new();

        /// <summary>Sayılmış satırların fark tutarlarının toplamı.
        /// Satırlar maskeliyken null döner.</summary>
        public decimal? TotalDifferenceAmount { get; set; }

        /// <summary>SnapshotTime sonrası kapsamdaki malzemelerde hareket oluştu mu.
        /// Bu bilgi yalnızca uyarıdır.</summary>
        public bool HasAnyActivitySinceSnapshot { get; set; }

        /// <summary>
        /// Yalnızca StartAsync yanıtında doldurulur.
        /// Bu şubedeki yoldaki transfer sayısını gösterir.
        /// </summary>
        public int InTransitTransferCount { get; set; }

        /// <summary>bkz. InTransitTransferCount - aynı gerekçeyle, bu şubede bekleyen (Gönderildi durumunda) mal kabul sayısı.</summary>
        public int PendingGoodsReceiptCount { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
