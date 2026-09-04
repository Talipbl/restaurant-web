using System;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - worker'ın çalışma zamanı ayarları.
    ///
    /// Kiracı ve şube burada duruyor çünkü worker bir HTTP isteğinin içinde koşmaz:
    /// <c>SiteScopeMiddleware</c> kapsamı istek başına sabitler, worker'ın böyle bir isteği
    /// yoktur ve kapsamı kendi turunda kendisi kurmak zorundadır. Değerleri kutu host'u
    /// <c>BranchBoxOptions</c>'tan bağlar; modül host'un yapılandırmasını tanımaz.
    /// </summary>
    public class DeviceWorkerOptions
    {
        public const string SectionName = "BranchBox:DeviceWorker";

        /// <summary>
        /// Nullable'dır çünkü <c>ICurrentTenant</c> sözleşmesinde null "host" demektir ve
        /// <see cref="Guid.Empty"/> ondan farklı, GERÇEK bir kiracı kimliğidir. İkisini
        /// karıştırmak, worker'ın hiçbir satırı göremediği sessiz bir arızaya yol açar.
        /// </summary>
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// Kutunun kimliği; kira sahibi adının önekini üretir. Kutuda tek worker koştuğu için
        /// "önek benim ama sahip ben değilim" olan bir iş, önceki süreçten kalmış demektir.
        /// </summary>
        public string BoxId { get; set; } = "box";

        /// <summary>Kuyruk boşken beklenecek asgari süre. Sıfır olamaz; boş kuyrukta yoğun döngü olur.</summary>
        public TimeSpan MinIdleDelay { get; set; } = TimeSpan.FromMilliseconds(200);

        /// <summary>
        /// Kuyruk boş kalmaya devam ettikçe çıkılacak azami bekleme. Bekleme her boş turda iki
        /// katına çıkar: yoğun serviste ilk fiş 200 ms içinde basılır, gece boyunca boş duran kutu
        /// veritabanını saniyede beş kez dövmez.
        /// </summary>
        public TimeSpan MaxIdleDelay { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Kira süresi. Uzun süren komutta kira, bu sürenin yarısında bir yenilenir.</summary>
        public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);

        /// <summary>
        /// Bir komutun çalışmasına tanınan azami süre. Aşılırsa adaptör iptal edilir ve sonuç
        /// BELİRSİZ sayılır — iptal edilmiş bir komutun cihazda çalışıp çalışmadığı bilinmez.
        /// </summary>
        public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(3);

        public string LeaseOwnerPrefix => $"box-{BoxId}-";

        public string LeaseOwner => $"{LeaseOwnerPrefix}{Environment.ProcessId}";
    }
}
