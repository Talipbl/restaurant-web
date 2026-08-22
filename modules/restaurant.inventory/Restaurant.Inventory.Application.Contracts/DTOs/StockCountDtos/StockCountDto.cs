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

        /// <summary>Sayılmış satırların fark tutarlarının toplamı (bkz. StockCountLine.DifferenceAmount). bkz. REST-211 - satırlar maskeliyken null döner.</summary>
        public decimal? TotalDifferenceAmount { get; set; }

        /// <summary>bkz. REST-167 - SnapshotTime sonrası kapsamdaki malzemelerde hareket oluşmuş mu (onay ekranında uyarı, engelleme değil).</summary>
        public bool HasAnyActivitySinceSnapshot { get; set; }

        /// <summary>
        /// bkz. REST-209 - yalnızca StartAsync yanıtında doludur (diğer uçlarda 0 kalır): bu şubeye
        /// "yolda" olan (gönderilmiş, henüz teslim alınmamış) transfer sayısı. Sayım sırasında bu
        /// mal depoda görülüp yanlışlıkla sayılmamalı - engelleme değil, bilgilendirme amaçlıdır.
        /// </summary>
        public int InTransitTransferCount { get; set; }

        /// <summary>bkz. InTransitTransferCount - aynı gerekçeyle, bu şubede bekleyen (Gönderildi durumunda) mal kabul sayısı.</summary>
        public int PendingGoodsReceiptCount { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
