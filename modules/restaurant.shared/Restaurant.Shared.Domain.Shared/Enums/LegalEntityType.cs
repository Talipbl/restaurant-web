namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Kiracının tüzel kişilik tipini belirtir.
    /// Vergi kimliği doğrulamasında kullanılır.
    /// </summary>
    public enum LegalEntityType
    {
        /// <summary>Şahıs şirketi - vergi kimliği TCKN'dir.</summary>
        SoleProprietorship = 1,

        /// <summary>Limited şirket.</summary>
        LimitedCompany = 2,

        /// <summary>Anonim şirket.</summary>
        JointStockCompany = 3,

        Other = 4
    }
}
