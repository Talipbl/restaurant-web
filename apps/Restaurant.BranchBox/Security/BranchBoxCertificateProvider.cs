using System.Security.Cryptography.X509Certificates;

namespace Restaurant.BranchBox.Security;

/// <summary>
/// bkz. REST-307 - kutunun LAN sertifikasını diskten okur ve TLS el sıkışması sırasında verir.
///
/// <b>Neden her handshake'te dosyaya bakılıyor:</b> sertifika kutuda ÜRETİLMEZ; bulut yeniler ve
/// senkron kanalından dosya olarak iner (kutuda ACME istemcisi, DNS API anahtarı veya cron
/// yoktur — çalınan bir kutu bir sır daha az taşır). Dosya sessizce değiştiği için, sertifika
/// başlangıçta bir kez okunsaydı yenileme ancak servis yeniden başlatılınca etkili olurdu; şube
/// gece yarısı yeniden başlatılmaz ve sertifika bir gün sessizce eskir.
///
/// <b>Sertifika yoksa süreç AYAKTA kalır.</b> Açılışta patlamak cazip görünür ama kilitlenme
/// üretir: sertifikayı indirecek olan senkron, ancak kutu çalışıyorken çalışır. Sertifikasız kutu
/// TLS veremez (terminaller bağlanamaz) ama buluta ulaşıp sertifikasını alabilir ve kendi kendini
/// onarır. Bu durum <see cref="GetStatus"/> üzerinden health'e yansır.
/// </summary>
public sealed class BranchBoxCertificateProvider : IDisposable
{
    private readonly BranchBoxOptions _options;
    private readonly ILogger<BranchBoxCertificateProvider> _logger;
    private readonly Lock _gate = new();

    private X509Certificate2? _certificate;
    private DateTime _loadedFileTimestampUtc;
    private string? _lastFailureReason;

    public BranchBoxCertificateProvider(
        BranchBoxOptions options,
        ILogger<BranchBoxCertificateProvider> logger)
    {
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Kestrel'in her TLS el sıkışmasında çağırdığı seçici. <c>null</c> dönmek "sertifikam yok"
    /// demektir; bağlantı reddedilir ama süreç ayakta kalır.
    /// </summary>
    public X509Certificate2? SelectCertificate()
    {
        if (!_options.HasCertificateConfiguration)
        {
            return null;
        }

        lock (_gate)
        {
            var path = _options.CertificatePath!;
            if (!File.Exists(path) || !File.Exists(_options.CertificateKeyPath!))
            {
                Invalidate($"Sertifika dosyası bulunamadı: {path}");
                return null;
            }

            // Dosya damgası: yenilenen sertifika yeni bir zaman damgasıyla iner ve bir sonraki
            // el sıkışmada otomatik devreye girer.
            var timestamp = File.GetLastWriteTimeUtc(path);
            if (_certificate != null && timestamp == _loadedFileTimestampUtc)
            {
                return _certificate;
            }

            try
            {
                var loaded = LoadFromPem(path, _options.CertificateKeyPath!);

                _certificate?.Dispose();
                _certificate = loaded;
                _loadedFileTimestampUtc = timestamp;
                _lastFailureReason = null;

                _logger.LogInformation(
                    "BranchBox LAN sertifikası yüklendi. Konu: {Subject}, geçerlilik sonu: {NotAfter:u}",
                    loaded.Subject,
                    loaded.NotAfter);

                return _certificate;
            }
            catch (Exception exception)
            {
                // Bozuk sertifika ESKİSİNİ DÜŞÜRMEZ: yarım inmiş bir dosya yüzünden çalışan
                // TLS'i kaybetmek, şubeyi bir yenileme hatası uğruna durdurmak olurdu.
                _logger.LogError(exception, "BranchBox LAN sertifikası yüklenemedi: {Path}", path);
                _lastFailureReason = exception.Message;
                return _certificate;
            }
        }
    }

    /// <summary>Health ucunun ve REST-292 alarmlarının okuduğu sertifika durumu.</summary>
    public BranchBoxCertificateStatus GetStatus(DateTime utcNow)
    {
        if (!_options.HasCertificateConfiguration)
        {
            return BranchBoxCertificateStatus.NotConfigured();
        }

        var certificate = SelectCertificate();
        if (certificate == null)
        {
            return BranchBoxCertificateStatus.Missing(_lastFailureReason);
        }

        return BranchBoxCertificateStatus.Loaded(
            certificate.Subject,
            certificate.NotAfter.ToUniversalTime(),
            utcNow,
            _options.CertificateExpiryWarningDays,
            _lastFailureReason);
    }

    private void Invalidate(string reason)
    {
        if (_lastFailureReason != reason)
        {
            _logger.LogWarning("BranchBox LAN sertifikası kullanılamıyor: {Reason}", reason);
        }

        _lastFailureReason = reason;
    }

    /// <summary>
    /// Let's Encrypt PEM çifti (fullchain + privkey) yükler.
    ///
    /// Export/import adımı Windows'ta ŞART: PEM'den kurulan sertifikanın özel anahtarı geçici
    /// (ephemeral) bir anahtar deposunda durur ve Schannel onu TLS sunucu sertifikası olarak
    /// kabul etmez — el sıkışma "sertifika yok" gibi başarısız olur. PKCS#12'ye export edip geri
    /// yüklemek anahtarı Schannel'in kullanabileceği biçime taşır.
    /// </summary>
    private static X509Certificate2 LoadFromPem(string certificatePath, string keyPath)
    {
        using var pem = X509Certificate2.CreateFromPemFile(certificatePath, keyPath);

        return X509CertificateLoader.LoadPkcs12(
            pem.Export(X509ContentType.Pfx),
            password: null,
            X509KeyStorageFlags.MachineKeySet | X509KeyStorageFlags.PersistKeySet);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _certificate?.Dispose();
            _certificate = null;
        }
    }
}
