using System;

namespace Restaurant.SiteController.Devices
{
    /// <summary>
    /// Bir cihaz komutunun sonucu.
    ///
    /// <see cref="DeviceCommandStatus.Unknown"/> ile <see cref="DeviceCommandStatus.Failed"/>
    /// AYNI ŞEY DEĞİLDİR ve bu ayrım bütün hata semantiğinin dayandığı yerdir: Failed, komutun
    /// çalışmadığını BİLDİĞİMİZ durumdur ve güvenle tekrar denenebilir. Unknown ise komutun
    /// çalışıp çalışmadığını bilmediğimiz durumdur — cevap kaybolmuştur. Yazıcıda Unknown'ı
    /// tekrar denemek fazladan bir fiş demektir (katlanılabilir); ödemede tekrar denemek İKİNCİ
    /// BİR TAHSİLAT demektir (katlanılamaz). Bu yüzden ödemede Unknown otomatik tekrar EDİLMEZ,
    /// yalnızca sağlayıcı durum sorgusu veya manuel mutabakat sonuçlandırır (bkz. ADR.md).
    /// </summary>
    public class DeviceCommandResult
    {
        public DeviceCommandStatus Status { get; init; }

        /// <summary>Makine tarafından okunabilir hata kodu; kullanıcıya gösterilecek metin bundan türetilir.</summary>
        public string? ErrorCode { get; init; }

        /// <summary>Teşhis için ayrıntı. Kullanıcıya doğrudan gösterilmez ve sır içermez.</summary>
        public string? Detail { get; init; }

        public DateTime CompletedAt { get; init; }

        public bool IsSuccess => Status == DeviceCommandStatus.Succeeded;

        /// <summary>Sonucun kesin olup olmadığı. Kesin değilse (Unknown/TimedOut) otomatik tekrar kararı çağırana ait değildir.</summary>
        public bool IsConclusive => Status is DeviceCommandStatus.Succeeded or DeviceCommandStatus.Failed;

        public static DeviceCommandResult Success(DateTime completedAt)
            => new() { Status = DeviceCommandStatus.Succeeded, CompletedAt = completedAt };

        public static DeviceCommandResult Failure(string errorCode, DateTime completedAt, string? detail = null)
            => new() { Status = DeviceCommandStatus.Failed, ErrorCode = errorCode, Detail = detail, CompletedAt = completedAt };

        public static DeviceCommandResult Timeout(DateTime completedAt, string? detail = null)
            => new() { Status = DeviceCommandStatus.TimedOut, Detail = detail, CompletedAt = completedAt };

        public static DeviceCommandResult Unknown(DateTime completedAt, string? detail = null)
            => new() { Status = DeviceCommandStatus.Unknown, Detail = detail, CompletedAt = completedAt };
    }

    public enum DeviceCommandStatus
    {
        /// <summary>Komut cihazda başarıyla tamamlandı.</summary>
        Succeeded = 1,

        /// <summary>Komut çalışmadı ve bunu KESİN olarak biliyoruz (ör. kâğıt yok, kapak açık). Güvenle tekrar denenebilir.</summary>
        Failed = 2,

        /// <summary>Cihaz süresi içinde cevap vermedi. Komutun çalışıp çalışmadığı BİLİNMİYOR.</summary>
        TimedOut = 3,

        /// <summary>Bağlantı koptu veya cevap kayboldu. Komutun çalışıp çalışmadığı BİLİNMİYOR.</summary>
        Unknown = 4
    }
}
