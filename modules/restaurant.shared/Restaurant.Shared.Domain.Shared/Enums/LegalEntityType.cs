namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-271 - kiracının tüzel kişilik tipi. Vergi kimliğinin hangi biçimde
    /// doğrulanacağını belirler: şahıs şirketinde TCKN (11 hane), diğerlerinde VKN (10 hane).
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
