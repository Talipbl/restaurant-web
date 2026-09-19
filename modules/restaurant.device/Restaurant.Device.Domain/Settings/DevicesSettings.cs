namespace Restaurant.Devices
{
    public static class DevicesSettings
    {
        public const string GroupName = "Devices";

        /// <summary>
        /// bkz. REST-319 - kutunun <c>Active</c> olabilmesi için başlangıç aktarımının
        /// (BranchBootstrapPackage) tamamlanıp doğrulanmış olması şart mı.
        ///
        /// <para>
        /// <b>Varsayılan kapalıdır</b> ve bu bilinçlidir: bayrak açıldığında enrollment artık
        /// kutuyu <c>Active</c> yapmaz, <c>Enrolled</c>'da bırakır. Bootstrap hattı (REST-319
        /// Faz 3–5) sahada çalışır hâle gelmeden bayrağı açmak, provizyonlanan her kutuyu
        /// aktive edilemez hâlde bırakırdı. Backfill ve pilot doğrulamasından sonra yeni
        /// kurulumlarda zorunlu hâle getirilecektir.
        /// </para>
        ///
        /// <para>
        /// Ayar KUTUNUN AKTİVASYON ANINDA değil, enrollment anında okunur; yani bayrak açıldıktan
        /// sonra provizyonlanan kutular bootstrap'a tabi olur, hâlihazırda <c>Active</c> olanlar
        /// olduğu gibi kalır.
        /// </para>
        /// </summary>
        public const string RequireBootstrapBeforeActivation =
            GroupName + ".RequireBootstrapBeforeActivation";

        /// <summary>
        /// bkz. REST-330 - kanal sağlığı görünümü bu kiracıda açık mı. <b>Varsayılan kapalı.</b>
        ///
        /// <para>
        /// Bayrak YAZMAYI değil GÖSTERMEYİ açar: heartbeat kanal raporları her durumda kabul edilip
        /// projeksiyona yazılır ve eski kutular düz alanlardan geriye doldurulur. Sıra: sözleşme
        /// kabulü + backfill → gözlem → bayrak. Bayrak backfill bitmeden açılsaydı, raporlamayan
        /// her kutu ekranda "bilinmiyor" dolu görünürdü.
        /// </para>
        /// </summary>
        public const string ChannelHealthEnabled = GroupName + ".ChannelHealth.Enabled";

        /// <summary>
        /// bkz. REST-331 - bu kiracının kutuları yazılım hedefini ÇEKEBİLİR mi. <b>Varsayılan
        /// kapalı.</b> Kapalıyken kutu "kanal kapalı" cevabı alır ve kurulu sürümünde kalır; host
        /// planı açıp hedef yazabilir, ama hiçbir kutu onu almaz. Geri alma yolu da budur.
        /// </summary>
        public const string RolloutEnabled = GroupName + ".Rollout.Enabled";

        /// <summary>
        /// bkz. REST-331 - bakım penceresinin başlangıcı, kiracının saat diliminde (<c>HH:mm</c>).
        /// Pencere gece yarısını geçebilir (ör. 23:00–05:00).
        /// </summary>
        public const string RolloutMaintenanceWindowStart = GroupName + ".Rollout.MaintenanceWindowStart";

        /// <summary>bkz. REST-331 - bakım penceresinin bitişi (<c>HH:mm</c>).</summary>
        public const string RolloutMaintenanceWindowEnd = GroupName + ".Rollout.MaintenanceWindowEnd";

        /// <summary>
        /// bkz. REST-331 Faz 4 - bu kiracının kutuları LAN sertifikasını buluttan yenileyebilir mi.
        /// <b>Varsayılan kapalı.</b> Kapalıyken bulut CSR kabul etmez ve verilmiş sertifika
        /// döndürmez; kutu elle kurulmuş sertifikasıyla çalışmaya devam eder. Geri alma yolu da
        /// budur — etkinleşmiş yönetilen sertifika kutuda kalır, yenilenmez.
        /// </summary>
        public const string CertificatesEnabled = GroupName + ".Certificates.Enabled";

        /// <summary>
        /// bkz. REST-330 - kanal bazlı bayatlık eşiği (dakika). Kanal raporu bu süreden eski ya da
        /// kanal bu süredir ilerlemiyorsa durum <c>Stale</c> olur.
        /// </summary>
        public static string ChannelStaleThresholdMinutes(ChannelHealth.BranchBoxChannel channel) =>
            GroupName + ".ChannelHealth." + channel + ".StaleThresholdMinutes";
    }
}
