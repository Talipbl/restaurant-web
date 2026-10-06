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

        /// <summary>
        /// Sürekli yapılandırma kanalı bu kiracıda açık mı. <b>Varsayılan kapalı:</b> davranış
        /// değiştiren yenilik geri alınabilir bir bayrakla ve kapalı başlar.
        ///
        /// <para>
        /// <b>Bayrak BULUTTA değerlendirilir:</b> kendisi de kiracı ayarıdır, kutuda değerlendirilseydi
        /// kanalı açmak için kanalın çalışıyor olması gerekirdi. Kanal merkezden açılıp kapatılır.
        /// </para>
        ///
        /// <para>
        /// Kapatmak bir GERİ ALMA yoludur: kanal durur, kutu elindeki yapılandırmayla çalışmaya
        /// devam eder. Kapatmak kutudaki ayarları geri almaz.
        /// </para>
        /// </summary>
        public const string ConfigurationSyncEnabled = GroupName + ".ConfigurationSyncEnabled";

        /// <summary>Reçete ve satış tanımı kanalının kiracı bazlı açma anahtarı.</summary>
        public const string DefinitionSyncEnabled = GroupName + ".DefinitionSyncEnabled";

        public const string CatalogChangeFeedEnabled = GroupName + ".CatalogChangeFeedEnabled";

        public const string IdentityChangeFeedEnabled = GroupName + ".IdentityChangeFeedEnabled";

        /// <summary>Buluttan BranchBox'a envanter komutu yönlendirme anahtarı.</summary>
        public const string InventoryCommandRoutingEnabled = GroupName + ".InventoryCommandRoutingEnabled";
    }
}
