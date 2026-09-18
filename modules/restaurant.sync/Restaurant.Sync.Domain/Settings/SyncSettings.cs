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
        /// bkz. REST-326 - sürekli yapılandırma kanalı bu kiracıda açık mı. <b>Varsayılan
        /// kapalı</b> (ana Story'nin 11. kabul kriteri: davranış değiştiren geçiş geri
        /// alınabilir bir bayrakla ve kapalı başlar).
        ///
        /// <para>
        /// <b>Bayrak BULUTTA değerlendirilir, kutuda değil.</b> Kutuda değerlendirilseydi
        /// kilitlenirdi: bayrağın kendisi de kiracı ayarıdır, yani kanalı açmak için kanalın
        /// çalışıyor olması gerekirdi. Bulut tarafında değerlendirmek ayrıca doğru operasyonel
        /// yerdir — kanal merkezden, şubeye dokunmadan açılıp kapatılabilir.
        /// </para>
        ///
        /// <para>
        /// Kapatmak bir GERİ ALMA yoludur: kanal durur, kutu elindeki yapılandırmayla çalışmaya
        /// devam eder. Kapatmak kutudaki ayarları geri almaz.
        /// </para>
        /// </summary>
        public const string ConfigurationSyncEnabled = GroupName + ".ConfigurationSyncEnabled";

        /// <summary>REST-327 reçete ve satış tanımı kanalının kiracı bazlı rollout anahtarı.</summary>
        public const string DefinitionSyncEnabled = GroupName + ".DefinitionSyncEnabled";

        public const string CatalogChangeFeedEnabled = GroupName + ".CatalogChangeFeedEnabled";

        public const string IdentityChangeFeedEnabled = GroupName + ".IdentityChangeFeedEnabled";

        /// <summary>REST-329 buluttan BranchBox'a envanter komutu yönlendirme anahtarı.</summary>
        public const string InventoryCommandRoutingEnabled = GroupName + ".InventoryCommandRoutingEnabled";
    }
}
