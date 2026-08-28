namespace Restaurant.Shared.Enums
{
    /// <summary>bkz. REST-216 - satış dışında kasaya giren/çıkan para hareketinin sebebi.</summary>
    public enum CashMovementType
    {
        /// <summary>Gider ödemesi (kasadan ödenen fatura, market alışverişi) - çıkış.</summary>
        ExpensePayment = 1,

        /// <summary>Avans / personel ödemesi - çıkış.</summary>
        StaffAdvance = 2,

        /// <summary>Kasadan para çekme (güvenlik amaçlı) - çıkış.</summary>
        CashWithdrawal = 3,

        /// <summary>Kasaya para ekleme (bozuk para takviyesi) - giriş.</summary>
        CashTopUp = 4
    }

    public static class CashMovementTypeExtensions
    {
        /// <summary>Yalnızca CashTopUp kasaya giriştir; diğer üç tür çıkıştır (bkz. CashMovementType üstü açıklamalar).</summary>
        public static bool IsCashIn(this CashMovementType type)
        {
            return type == CashMovementType.CashTopUp;
        }
    }
}
