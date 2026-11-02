namespace Restaurant.Devices
{
    public static class DevicesSettings
    {
        public const string GroupName = "Devices";

        /// <summary>
        /// Bu kiracının kutuları yazılım hedefini ÇEKEBİLİR mi. <b>Varsayılan
        /// kapalı.</b> Kapalıyken kutu "kanal kapalı" cevabı alır ve kurulu sürümünde kalır; host
        /// planı açıp hedef yazabilir, ama hiçbir kutu onu almaz. Geri alma yolu da budur.
        /// </summary>
        public const string RolloutEnabled = GroupName + ".Rollout.Enabled";

        /// <summary>
        /// Bakım penceresinin başlangıcı, kiracının saat diliminde (<c>HH:mm</c>).
        /// Pencere gece yarısını geçebilir (ör. 23:00–05:00).
        /// </summary>
        public const string RolloutMaintenanceWindowStart = GroupName + ".Rollout.MaintenanceWindowStart";

        /// <summary>Bakım penceresinin bitişi (<c>HH:mm</c>).</summary>
        public const string RolloutMaintenanceWindowEnd = GroupName + ".Rollout.MaintenanceWindowEnd";

        /// <summary>
        /// Bu kiracının kutuları LAN sertifikasını buluttan yenileyebilir mi.
        /// <b>Varsayılan kapalı.</b> Kapalıyken bulut CSR kabul etmez ve verilmiş sertifika
        /// döndürmez; kutu elle kurulmuş sertifikasıyla çalışmaya devam eder. Geri alma yolu da
        /// budur — etkinleşmiş yönetilen sertifika kutuda kalır, yenilenmez.
        /// </summary>
        public const string CertificatesEnabled = GroupName + ".Certificates.Enabled";

        /// <summary>
        /// Kanal bazlı bayatlık eşiği (dakika). Kanal raporu bu süreden eski ya da
        /// kanal bu süredir ilerlemiyorsa durum <c>Stale</c> olur.
        /// </summary>
        public static string ChannelStaleThresholdMinutes(ChannelHealth.BranchBoxChannel channel) =>
            GroupName + ".ChannelHealth." + channel + ".StaleThresholdMinutes";
    }
}
