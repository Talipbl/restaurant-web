namespace Restaurant.Devices.Enums
{
    /// <summary>
    /// bkz. REST-281 - kutu içi cihaz komut kuyruğundaki bir işin durumu.
    ///
    /// <see cref="Failed"/> ile <see cref="Unknown"/> ayrı tutulur ve bu ayrım kuyruğun bütün
    /// davranışını belirler: Failed, komutun çalışmadığını BİLDİĞİMİZ durumdur ve güvenle tekrar
    /// denenir; Unknown ise cevabın kaybolduğu durumdur — çalışmış da olabilir. Ödemede Unknown
    /// otomatik tekrar EDİLMEZ (çift tahsilat), bu yüzden doğrudan mutabakata düşer.
    /// </summary>
    public enum DeviceCommandStatus
    {
        /// <summary>Kuyrukta, alınmayı bekliyor.</summary>
        Pending = 1,

        /// <summary>Bir çalışan tarafından kiralandı (lease) ve işleniyor.</summary>
        Claimed = 2,

        /// <summary>Cihazda başarıyla tamamlandı.</summary>
        Succeeded = 3,

        /// <summary>Kesin olarak başarısız oldu ve tekrar denenecek (bkz. NextAttemptAt).</summary>
        Failed = 4,

        /// <summary>Sonuç belirsiz. Otomatik tekrar edilmez; insan müdahalesi veya durum sorgusu gerekir.</summary>
        Unknown = 5,

        /// <summary>Deneme hakkı tükendi. Kuyruktan çıkarıldı, operatör görünümünde bekliyor.</summary>
        DeadLettered = 6
    }
}
