using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.SiteController.Devices
{
    /// <summary>
    /// YN ÖKC / banka POS adaptörü.
    ///
    /// Kesintide kart ödemesi bu adaptörle DEĞİL, cihazda manuel tutar girişiyle alınır
    /// (bkz. ADR.md ve REST-280): ÖKC tek başına çalışan bir yazarkasa POS'tur, entegrasyon
    /// isteğe bağlı bir ektir. Dolayısıyla bu sözleşme offline hedefinin önkoşulu değil,
    /// çevrimiçi konfor yoludur.
    ///
    /// <see cref="QueryStatusAsync"/> bu arayüzün en kritik üyesidir: belirsiz sonucu
    /// sonuçlandırmanın TEK güvenli yolu odur. Bu yüzden bir üreticiyle çalışmaya karar
    /// verirken sorulacak ilk teknik sorulardan biri "işlem sorgulama API'si var mı"dır.
    /// </summary>
    public interface IPaymentTerminalAdapter : IDeviceAdapter
    {
        /// <summary>
        /// Ödemeyi başlatır. <paramref name="request"/> içindeki idempotency anahtarı üst
        /// katmandan gelir ve adaptör bunu sağlayıcıya AYNEN taşır — aynı anahtarla ikinci
        /// çağrı ikinci tahsilat üretmemelidir.
        /// </summary>
        Task<PaymentResult> StartPaymentAsync(PaymentRequest request, CancellationToken cancellationToken = default);

        /// <summary>Başlatılmış ama henüz sonuçlanmamış işlemi iptal etmeyi dener.</summary>
        Task<PaymentResult> CancelAsync(string clientRequestId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Belirsiz kalmış bir işlemin gerçek sonucunu sağlayıcıdan sorar. Unknown durumundan
        /// çıkmanın otomatik tekrar OLMAYAN tek yolu budur.
        /// </summary>
        Task<PaymentResult> QueryStatusAsync(string clientRequestId, CancellationToken cancellationToken = default);

        /// <summary>İade/void. Mali sorumluluk gerektirdiği için üst katmanda ayrı yetki ister.</summary>
        Task<PaymentResult> RefundAsync(RefundRequest request, CancellationToken cancellationToken = default);
    }

    public class PaymentRequest
    {
        /// <summary>Üst katmanın ürettiği idempotency anahtarı; aynı anahtar = aynı işlem.</summary>
        public required string ClientRequestId { get; init; }

        public required decimal Amount { get; init; }

        /// <summary>Bahşiş, tutara DAHİL DEĞİLDİR (bkz. Payment.Tip) — ayrı taşınır.</summary>
        public decimal Tip { get; init; }

        public required string Currency { get; init; }

        /// <summary>Kart / yemek kartı ayrımı gibi, sağlayıcıya iletilecek ödeme yöntemi ipucu.</summary>
        public string? MethodHint { get; init; }
    }

    public class RefundRequest
    {
        public required string ClientRequestId { get; init; }

        /// <summary>İade edilecek özgün işlemin sağlayıcı referansı.</summary>
        public required string OriginalProviderTransactionId { get; init; }

        public required decimal Amount { get; init; }

        public required string Currency { get; init; }
    }

    /// <summary>
    /// Ödeme sonucu. PAN/CVV BURADA TAŞINMAZ; yalnızca sağlayıcının paylaşmasına izin verdiği
    /// maskeli veri tutulur ve bu alanlar loglara da yazılmaz.
    /// </summary>
    public class PaymentResult
    {
        public PaymentOutcome Outcome { get; init; }

        public string? ProviderTransactionId { get; init; }

        public string? AuthorizationCode { get; init; }

        /// <summary>Yalnızca maskeli hâl (ör. "**** **** **** 1234").</summary>
        public string? MaskedPan { get; init; }

        public string? ErrorCode { get; init; }

        public string? Detail { get; init; }

        public DateTime CompletedAt { get; init; }

        /// <summary>
        /// Sonucun kesin olup olmadığı. Kesin değilse üst katman <c>Payment</c> kaydı OLUŞTURMAZ
        /// ve işlemi mutabakat kuyruğuna düşürür.
        /// </summary>
        public bool IsConclusive => Outcome is PaymentOutcome.Approved or PaymentOutcome.Declined or PaymentOutcome.Cancelled;
    }

    public enum PaymentOutcome
    {
        /// <summary>Onaylandı. Payment kaydı YALNIZCA bu sonuçta oluşur.</summary>
        Approved = 1,

        /// <summary>Reddedildi. Payment kaydı oluşmaz; kasiyer başka yöntem deneyebilir.</summary>
        Declined = 2,

        /// <summary>İptal edildi (müşteri vazgeçti / kasiyer iptal etti).</summary>
        Cancelled = 3,

        /// <summary>
        /// Sonuç bilinmiyor. OTOMATİK TEKRAR EDİLMEZ — çift tahsilat riski budur. Yalnızca
        /// <see cref="IPaymentTerminalAdapter.QueryStatusAsync"/> veya manuel mutabakat sonuçlandırır.
        /// </summary>
        Unknown = 4
    }
}
