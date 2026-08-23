using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-229 - mutfak hazırlık süresi raporunun ham veri kaynağı. YALNIZCA FiredAt/ReadyAt/
    /// DeliveredAt'ının ÜÇÜ DE dolu olan satırlar döner - bkz. Jira kuralı "damgalar eklenmeden
    /// önceki satırlarda süre hesaplanamaz; rapor o dönem için boş döner, tahmin üretilmez" VE
    /// OrderLine.ReadyAt sınıf üstü açıklaması "MarkDeliveredDirectly (mutfak atlanan yol)
    /// ReadyAt'ı HİÇ doldurmaz" - bu satırlar da BİLEREK dışarıda bırakılır (aksi halde "0 dakika
    /// hazırlık" gibi görünüp ortalamayı yapay şekilde düşürürlerdi).
    /// </summary>
    public class KitchenPerformanceFactsDto
    {
        public List<LinePrepFactDto> Lines { get; set; } = new();
    }

    public class LinePrepFactDto
    {
        public Guid OrderId { get; set; }

        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        /// <summary>0-23, FiredAt'in ham saati.</summary>
        public int Hour { get; set; }

        /// <summary>FiredAt -> ReadyAt (mutfak performansı).</summary>
        public decimal PrepMinutes { get; set; }

        /// <summary>ReadyAt -> DeliveredAt (servis performansı).</summary>
        public decimal ServiceDelayMinutes { get; set; }

        /// <summary>FiredAt -> DeliveredAt (müşterinin algıladığı toplam süre).</summary>
        public decimal TotalMinutes { get; set; }
    }
}
