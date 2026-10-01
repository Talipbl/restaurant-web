using System;

namespace Restaurant.Devices.Adapters
{
    /// <summary>
    /// Bir cihaz komutunun sonucu.
    ///
    /// <see cref="DeviceOutcome.Unknown"/> ile <see cref="DeviceOutcome.Failed"/>
    /// AYNI ŞEY DEĞİLDİR ve bu ayrım bütün hata semantiğinin dayandığı yerdir: Failed, komutun
    /// çalışmadığını BİLDİĞİMİZ durumdur ve güvenle tekrar denenebilir. Unknown ise komutun
    /// çalışıp çalışmadığını bilmediğimiz durumdur — cevap kaybolmuştur. Yazıcıda Unknown'ı
    /// tekrar denemek fazladan bir fiş demektir (katlanılabilir); ödemede tekrar denemek İKİNCİ
    /// BİR TAHSİLAT demektir (katlanılamaz). Bu yüzden ödemede Unknown otomatik tekrar EDİLMEZ,
    /// yalnızca sağlayıcı durum sorgusu veya manuel mutabakat sonuçlandırır (bkz. ADR.md).
    /// </summary>
    public class DeviceCommandResult
    {
        /// <summary>
        /// Cihazın verdiği sonuç. Kuyruktaki <c>Restaurant.Devices.Enums.DeviceCommandStatus</c>
        /// ile KARIŞTIRILMAMALIDIR ve adı bu yüzden ondan farklıdır: kuyruk durumu işin kuyruktaki
        /// yaşam döngüsüdür (Pending/Claimed/DeadLettered), bu ise cihazın tek bir denemede ne
        /// dediğidir. İkisi arasındaki çeviri komut TÜRÜNE bağlıdır ve tek bir yerde durur
        /// (bkz. <c>DeviceCommandRetryPolicy</c>, REST-310).
        /// </summary>
        public DeviceOutcome Status { get; init; }

        /// <summary>Makine tarafından okunabilir hata kodu; kullanıcıya gösterilecek metin bundan türetilir.</summary>
        public string? ErrorCode { get; init; }

        /// <summary>Teşhis için ayrıntı. Kullanıcıya doğrudan gösterilmez ve sır içermez.</summary>
        public string? Detail { get; init; }

        public DateTime CompletedAt { get; init; }

        public bool IsSuccess => Status == DeviceOutcome.Succeeded;

        /// <summary>Sonucun kesin olup olmadığı. Kesin değilse (Unknown/TimedOut) otomatik tekrar kararı çağırana ait değildir.</summary>
        public bool IsConclusive => Status is DeviceOutcome.Succeeded or DeviceOutcome.Failed;

        public static DeviceCommandResult Success(DateTime completedAt)
            => new() { Status = DeviceOutcome.Succeeded, CompletedAt = completedAt };

        public static DeviceCommandResult Failure(string errorCode, DateTime completedAt, string? detail = null)
            => new() { Status = DeviceOutcome.Failed, ErrorCode = errorCode, Detail = detail, CompletedAt = completedAt };

        public static DeviceCommandResult Timeout(DateTime completedAt, string? detail = null)
            => new() { Status = DeviceOutcome.TimedOut, Detail = detail, CompletedAt = completedAt };

        public static DeviceCommandResult Unknown(DateTime completedAt, string? detail = null)
            => new() { Status = DeviceOutcome.Unknown, Detail = detail, CompletedAt = completedAt };
    }

    public enum DeviceOutcome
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
