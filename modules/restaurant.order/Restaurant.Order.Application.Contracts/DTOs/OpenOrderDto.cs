using System;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-221 kabul kriteri - "hangi masalarda açık adisyon var, ne kadar süredir açık, tutarı
    /// ne". Gün sonu (REST-219) ve tam sayım (REST-208/215) "gün kapatılamıyor" uyarısında müdürün
    /// bakacağı liste budur.
    /// </summary>
    public class OpenOrderDto
    {
        public Guid Id { get; set; }

        public string OrderNumber { get; set; } = string.Empty;

        public Guid? TableId { get; set; }

        public string? TableNumber { get; set; }

        /// <summary>ServiceType enum değeri.</summary>
        public int ServiceType { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int SalesChannel { get; set; }

        public DateTime OpenedAt { get; set; }

        public Guid? OpenedByUserId { get; set; }

        public int ElapsedMinutes { get; set; }

        /// <summary>bkz. OrderSettings.LongOpenOrderThresholdMinutes - unutulmuş/kaçak adisyon vurgusu (bkz. Jira kural #4).</summary>
        public bool IsLongOpen { get; set; }

        /// <summary>Order.TotalAmount - şu ana kadarki (henüz kapanmamış) toplam.</summary>
        public decimal CurrentAmount { get; set; }
    }
}
