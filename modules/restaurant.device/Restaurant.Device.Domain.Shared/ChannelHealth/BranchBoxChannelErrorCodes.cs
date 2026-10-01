namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// bkz. REST-330 - kanal raporlarındaki güvenli hata KODLARI. Kutu ve bulut aynı kodları
    /// kullanır; serbest metin hata mesajı buluta kod yerine taşınmaz.
    /// </summary>
    public static class BranchBoxChannelErrorCodes
    {
        public const string Prefix = "BranchBox:Channel:";

        /// <summary>Kanalın son senkron denemesi başarısız.</summary>
        public static string SyncFailed(BranchBoxChannel channel) => Prefix + channel + ":SyncFailed";

        /// <summary>Kutu bu kanalın sağlığını okuyamadı (katkıcı istisna attı).</summary>
        public static string CollectFailed(BranchBoxChannel channel) => Prefix + channel + ":CollectFailed";
    }
}
