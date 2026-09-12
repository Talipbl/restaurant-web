namespace Restaurant.Sync
{
    public static class SyncSettings
    {
        public const string GroupName = "Sync";

        /// <summary>
        /// bkz. REST-322 - kiracının verdiği cutover onayının, <b>yeni bir geçiş başlatma</b>
        /// süresi (saat).
        ///
        /// <para>
        /// Süre koda gömülmez çünkü gerçek akış kiracıdan kiracıya değişir: "müdür öğleden sonra
        /// onaylar, gece geçiş yapılır" tipik, ama bazı işletmelerde onay ile geçiş arasında
        /// günler olur. Sürenin <b>yalnız başlatmayı</b> sınırladığına dikkat: pakete bağlanmış
        /// onay süre dolsa da tüketilebilir, aksi hâlde kilitli şube + süresi dolmuş onay
        /// yalnız acil müdahaleyle çıkılan bir kilitlenme olurdu (bkz. ADR.md).
        /// </para>
        /// </summary>
        public const string CutoverAuthorizationLifetimeInHours =
            GroupName + ".CutoverAuthorizationLifetimeInHours";
    }
}
