namespace Restaurant.Devices.Enums
{
    /// <summary>
    /// bkz. REST-322 - bir kutu eylemini yapan tarafın kimliği.
    ///
    /// <para>
    /// Kullanıcının kim olduğundan AYRI bir bilgidir ve denetim izinde ayrıca tutulur: host ve
    /// kiracı kullanıcıları aynı kullanıcı tablosunda yaşadığı için, kaydı sonradan okurken
    /// "bu kişi o an host muydu" sorusunu cevaplayacak bir şey kalmaz. Denetimin en çok sorulan
    /// sorusu ise tam da budur — "dükkânı kim kapattı, biz mi platform mu".
    /// </para>
    /// </summary>
    public enum BranchBoxActorSide
    {
        /// <summary>Kiracının kendi kullanıcısı (şube müdürü, kiracı yöneticisi).</summary>
        Tenant = 1,

        /// <summary>Platform (host) kullanıcısı; kutuyu kuran ve geçişi yürüten taraf.</summary>
        Host = 2,

        /// <summary>
        /// Kullanıcı değil, makine: kutunun kendisi ya da bir arka plan işi. Kimlik sırrıyla
        /// tanınır ve host/kiracı ayrımının dışındadır.
        /// </summary>
        Machine = 3
    }
}
