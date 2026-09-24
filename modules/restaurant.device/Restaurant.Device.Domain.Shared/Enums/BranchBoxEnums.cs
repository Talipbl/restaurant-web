namespace Restaurant.Devices.Enums
{
    /// <summary>
    /// bkz. REST-281, REST-319 - bir şube kutusunun bulut tarafındaki yaşam döngüsü.
    ///
    /// <para>
    /// <b>Mantıksal sıra sayısal sıra DEĞİLDİR:</b>
    /// <c>Pending → Enrolled → Syncing → Ready → Active</c> (yan dal: <c>Failed</c>).
    /// <c>Active = 2</c> bilinçli olarak korunuyor — değer veritabanında duruyor ve
    /// yeniden numaralandırmak sahadaki her kutunun durumunu sessizce kaydırırdı. Sıra
    /// gerektiğinde <see cref="BranchBoxStatusExtensions"/> üzerinden sorulur, sayısal
    /// karşılaştırmayla DEĞİL.
    /// </para>
    /// </summary>
    public enum BranchBoxStatus
    {
        /// <summary>Kayıt açıldı, kutu henüz enrollment token'ıyla kendini tanıtmadı.</summary>
        Pending = 1,

        /// <summary>
        /// Şubenin yazma otoritesi kutuya geçti; satış ve komut gönderimi açık.
        /// Buraya yalnızca <see cref="Ready"/>'den, tek ve atomik bir aktivasyon
        /// operasyonuyla gelinir (bkz. REST-319).
        /// </summary>
        Active = 2,

        /// <summary>
        /// Kimliği iptal edildi; buluta bağlanamaz. Kutu tarafındaki karşılığı: açık vardiyayı
        /// tamamlar, vardiya kapandıktan sonra yeniden açılmaz (bkz. ADR.md → revoke).
        /// </summary>
        Revoked = 3,

        /// <summary>
        /// bkz. REST-319 - kalıcı kimlik sırrı alındı, kutu buluta bağlanabiliyor; ama şubenin
        /// yazma otoritesi HENÜZ kutuda değil. Enrollment cevabı tek başına kutuyu
        /// <see cref="Active"/> yapmaz.
        /// </summary>
        Enrolled = 4,

        /// <summary>Başlangıç paketi indiriliyor veya uygulanıyor.</summary>
        Syncing = 5,

        /// <summary>
        /// Zorunlu bölümler uygulandı, doğrulamalar geçti ve geçiş önkoşulları sağlandı.
        /// Aktivasyon bekliyor.
        /// </summary>
        Ready = 6,

        /// <summary>
        /// Başlangıç aktarımı başarısız. Hata görünürdür; güvenli ve idempotent yeniden deneme
        /// yapılabilir — <see cref="Failed"/> bir çıkmaz değil, <see cref="Syncing"/>'e dönülebilen
        /// bir duraktır.
        /// </summary>
        Failed = 7
    }

    /// <summary>
    /// bkz. REST-319 - bir kutu uç noktasının istediği asgari erişim seviyesi.
    /// Kimlik doğrulaması ile YAZMA OTORİTESİ ayrı sorulardır; ikisini tek
    /// <c>Status == Active</c> kontrolüne bağlamak, bootstrap sırasında kutunun kendi paketini
    /// indiremmesine yol açardı.
    /// </summary>
    public enum BranchBoxAccessLevel
    {
        /// <summary>
        /// Kutu kimliği geçerli ve buluta bağlanabilir (<c>Enrolled</c>, <c>Syncing</c>,
        /// <c>Ready</c>, <c>Active</c>). Heartbeat, bootstrap paketi indirme ve sır rotasyonu
        /// bu seviyeye bakar.
        /// </summary>
        Connectable = 0,

        /// <summary>
        /// Şubenin yazma otoritesi kutuda (<c>Active</c>). Satış, komut gönderimi ve katalog
        /// delta kanalı bu seviyeye bakar. <b>Varsayılan budur</b> — yeni bir uç nokta kazara
        /// gevşek seviyeye düşmesin.
        /// </summary>
        Active = 1
    }

    /// <summary>bkz. REST-319 - durum sorularının tek yeri; çağıranlar enum değerlerini elle karşılaştırmaz.</summary>
    public static class BranchBoxStatusExtensions
    {
        /// <summary>
        /// Kutu buluta bağlanabilir mi (kimliği geçerli, iptal edilmemiş, provizyonu tamamlanmış).
        ///
        /// <para>
        /// bkz. REST-331 - <c>Failed</c> DAHİL: başarısız aktarım kutunun kimliğini geçersiz kılmaz
        /// ve yeniden deneme <c>Failed → Syncing</c> geçişini manifest isteği tetikler
        /// (bkz. <c>BranchBootstrapAppService.GetManifestAsync</c>). Dışarıda bırakılınca kutu
        /// manifesti ve kimlik snapshot'ını da alamıyor, yani <c>IsBootstrapping</c>'in
        /// öngördüğü yeniden deneme hiç başlayamıyordu; heartbeat de reddedildiği için kutu
        /// bulutta çevrimdışı görünüyordu.
        /// </para>
        /// </summary>
        public static bool IsConnectable(this BranchBoxStatus status)
        {
            return status is BranchBoxStatus.Enrolled
                or BranchBoxStatus.Syncing
                or BranchBoxStatus.Ready
                or BranchBoxStatus.Failed
                or BranchBoxStatus.Active;
        }

        /// <summary>Başlangıç aktarımı sürüyor veya sürebilir mi.</summary>
        public static bool IsBootstrapping(this BranchBoxStatus status)
        {
            return status is BranchBoxStatus.Enrolled
                or BranchBoxStatus.Syncing
                or BranchBoxStatus.Failed;
        }

        /// <summary>İstenen erişim seviyesini karşılıyor mu.</summary>
        public static bool Satisfies(this BranchBoxStatus status, BranchBoxAccessLevel access)
        {
            return access == BranchBoxAccessLevel.Active
                ? status == BranchBoxStatus.Active
                : status.IsConnectable();
        }
    }

    /// <summary>
    /// bkz. REST-320 - kutunun bildirdiği başlangıç aktarımı KOŞUSUNUN durumu.
    ///
    /// <para>
    /// <see cref="BranchBoxStatus"/> ile karıştırılmamalı: kutu durumu bulutun kendi durum
    /// makinesidir, bu ise kutudaki koşunun o anki hâli. İkisi bilerek ayrı: koşu
    /// <see cref="Failed"/> iken kutu hâlâ <c>Syncing</c> olabilir (kutu yeniden deneyecektir) —
    /// "aktarım takıldı mı" sorusunu ancak bu alan cevaplar.
    /// </para>
    ///
    /// <para>
    /// Değerler <c>Restaurant.Sync</c> modülündeki <c>BootstrapRunStatus</c> ile aynı; tip
    /// kopyalandı çünkü Devices modülü Sync'i bilmez ve bilmemelidir. Eşleme kutu tarafında,
    /// heartbeat doldurulurken yapılır.
    /// </para>
    /// </summary>
    public enum BranchBoxBootstrapRunStatus
    {
        /// <summary>İndiriliyor veya uygulanıyor.</summary>
        Running = 1,

        /// <summary>Bütün zorunlu bölümler uygulandı ve doğrulandı.</summary>
        Completed = 2,

        /// <summary>Başarısız; son doğrulanmış checkpoint'ten devam edilebilir.</summary>
        Failed = 3
    }

    /// <summary>BranchBox saat otoritesinin buluta bildirdiği sağlık durumu.</summary>
    public enum BranchBoxClockStatus
    {
        Unsynchronized = 0,
        Healthy = 1,
        Warning = 2
    }

    /// <summary>
    /// bkz. REST-281 - kutuya bağlı cihaz türü. Kutu tarafındaki adaptör sözleşmeleri
    /// (<c>IPrinterAdapter</c>, <c>ICashDrawerAdapter</c>, <c>IPaymentTerminalAdapter</c>) bu
    /// türle eşleşir; tür bulut kaydında da tutulur ki sağlık görünümü cihazı tanıyabilsin.
    /// </summary>
    public enum DeviceKind
    {
        Printer = 1,

        CashDrawer = 2,

        PaymentTerminal = 3,

        BarcodeScanner = 4
    }
}
