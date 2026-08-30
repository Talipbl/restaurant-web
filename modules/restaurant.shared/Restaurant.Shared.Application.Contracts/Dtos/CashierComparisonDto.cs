using System;

namespace Restaurant.Shared.Dtos
{
    /// <summary>Kasiyer/vardiya bazında karşılaştırma; belirli bir kasiyerde sistematik açık oluşuyorsa öne çıkarılır.</summary>
    public class CashierComparisonDto
    {
        public Guid CashierUserId { get; set; }

        public string? CashierDisplayName { get; set; }

        public int SessionCount { get; set; }

        /// <summary>İşaretli toplam - açık ve fazla birbirini götürebilir, bkz. AverageDifference asıl gösterge.</summary>
        public decimal TotalDifference { get; set; }

        public decimal AverageDifference { get; set; }

        public int NegativeSessionCount { get; set; }

        /// <summary>En az 2 kapanmış oturum VE oturumların yarısından fazlası açık verdiyse true.</summary>
        public bool IsSystematicShortfall { get; set; }
    }
}
