using System.Security.Cryptography.X509Certificates;

namespace Restaurant.BranchBox.Security;

/// <summary>
/// LAN sertifikasını yöneten servis. Sertifika yönetilen dizinden (bkz. REST-331 Faz 4,
/// <see cref="Certificates.BranchBoxLanCertificateStore"/>) ya da elle kurulmuş
/// <see cref="BranchBoxOptions.CertificatePath"/>'ten okunur.
/// <para><b>Sertifika yoksa süreç ayakta kalır.</b> Açılışta patlamak cazip görünür ama kilitlenme
/// üretir: sertifikayı indirecek olan senkron, ancak kutu çalışıyorken çalışır. Sertifikasız kutu
/// TLS veremez (terminaller bağlanamaz) ama buluta ulaşıp sertifikasını alabilir ve kendi kendini
/// onarır. Bu durum <see cref="GetStatus"/> üzerinden health'e yansır.</para>
/// </summary>
public sealed class BranchBoxCertificateProvider : IDisposable
{
    private readonly BranchBoxOptions _options;
    private readonly Certificates.BranchBoxLanCertificateStore? _managedStore;
    private readonly ILogger<BranchBoxCertificateProvider> _logger;
    private readonly Lock _gate = new();

    private X509Certificate2? _certificate;
    private string? _loadedPath;
    private DateTime _loadedFileTimestampUtc;
    private string? _lastFailureReason;

    public BranchBoxCertificateProvider(
        BranchBoxOptions options,
        ILogger<BranchBoxCertificateProvider> logger,
        Certificates.BranchBoxLanCertificateStore? managedStore = null)
    {
        _options = options;
        _logger = logger;
        _managedStore = managedStore;
    }

    /// <summary>
    /// Kestrel'in her TLS el sıkışmasında çağırdığı seçici. <c>null</c> dönmek "sertifikam yok"
    /// demektir; bağlantı reddedilir ama süreç ayakta kalır.
    ///
    /// <para>
    /// bkz. REST-331 Faz 4 - aday sırası: yönetilen <c>current</c> → yönetilen <c>previous</c>
    /// (geri dönüş) → yapılandırılmış yol (elle kurulmuş sertifika). Yüklenemeyen aday bir
    /// sonrakine düşer; hiçbiri yüklenemezse o an sunulan sertifika korunur.
    /// </para>
    /// </summary>
    public X509Certificate2? SelectCertificate()
    {
        lock (_gate)
        {
            var anyCandidate = false;
            foreach (var (certificatePath, keyPath) in GetCandidates())
            {
                if (!File.Exists(certificatePath) || !File.Exists(keyPath))
                {
                    continue;
                }

                anyCandidate = true;

                // Dosya damgası: yenilenen sertifika yeni bir zaman damgasıyla iner ve bir sonraki
                // el sıkışmada otomatik devreye girer.
                var timestamp = File.GetLastWriteTimeUtc(certificatePath);
                if (_certificate != null && certificatePath == _loadedPath && timestamp == _loadedFileTimestampUtc)
                {
                    return _certificate;
                }

                try
                {
                    var loaded = LoadFromPem(certificatePath, keyPath);

                    _certificate?.Dispose();
                    _certificate = loaded;
                    _loadedPath = certificatePath;
                    _loadedFileTimestampUtc = timestamp;
                    _lastFailureReason = null;

                    _logger.LogInformation(
                        "BranchBox LAN sertifikası yüklendi. Konu: {Subject}, geçerlilik sonu: {NotAfter:u}, kaynak: {Path}",
                        loaded.Subject,
                        loaded.NotAfter,
                        certificatePath);

                    return _certificate;
                }
                catch (Exception exception)
                {
                    // Bozuk sertifika ESKİSİNİ DÜŞÜRMEZ: yarım inmiş bir dosya yüzünden çalışan
                    // TLS'i kaybetmek, şubeyi bir yenileme hatası uğruna durdurmak olurdu.
                    _logger.LogError(exception, "BranchBox LAN sertifikası yüklenemedi: {Path}", certificatePath);
                    _lastFailureReason = exception.Message;
                }
            }

            if (!anyCandidate)
            {
                Invalidate(_options.HasCertificateConfiguration
                    ? $"Sertifika dosyası bulunamadı: {_options.CertificatePath}"
                    : "Yönetilen sertifika henüz yok.");
                return null;
            }

            return _certificate;
        }
    }

    /// <summary>Sertifika kaynağı var mı: elle yapılandırılmış yol ya da yönetilen sertifika döngüsü.</summary>
    public bool IsConfigured => _options.HasCertificateConfiguration || _managedStore != null;

    private IEnumerable<(string CertificatePath, string KeyPath)> GetCandidates()
    {
        if (_managedStore != null)
        {
            try
            {
                _managedStore.Recover();
            }
            catch (IOException exception)
            {
                _logger.LogError(exception, "Yönetilen LAN sertifikası dizini onarılamadı.");
            }

            if (_managedStore.GetPair(_managedStore.CurrentDirectory) is { } current)
            {
                yield return current;
            }

            if (_managedStore.GetPair(_managedStore.PreviousDirectory) is { } previous)
            {
                yield return previous;
            }
        }

        if (_options.HasCertificateConfiguration)
        {
            yield return (_options.CertificatePath!, _options.CertificateKeyPath!);
        }
    }

    public BranchBoxCertificateStatus GetStatus(DateTime utcNow)
    {
        if (!IsConfigured)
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
    ///
    /// <para>
    /// bkz. REST-331 Faz 4 - önce makine deposu denenir, erişim reddedilirse KULLANICI deposuna
    /// (yine kalıcı) düşülür. ECDSA anahtarı CNG makine deposuna (<c>ProgramData\Microsoft\Crypto\Keys</c>)
    /// yazılır ve yönetici olmayan hesap — kutu servisi LocalService'tir — oraya yazamaz:
    /// "Erişim engellendi". RSA başka bir depoya düştüğü için elle kurulan RSA sertifikada bu
    /// görünmüyordu. Tuzağın özü makine/kullanıcı değil, ephemeral/kalıcı ayrımıdır; kalıcı
    /// kullanıcı anahtarı Schannel'de sunucu sertifikası olarak çalışır (loopback el sıkışmasıyla
    /// doğrulandı).
    /// </para>
    /// </summary>
    public static X509Certificate2 LoadFromPem(string certificatePath, string keyPath)
    {
        using var pem = X509Certificate2.CreateFromPemFile(certificatePath, keyPath);
        var pfx = pem.Export(X509ContentType.Pfx);

        try
        {
            return X509CertificateLoader.LoadPkcs12(
                pfx,
                password: null,
                X509KeyStorageFlags.MachineKeySet | X509KeyStorageFlags.PersistKeySet);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return X509CertificateLoader.LoadPkcs12(
                pfx,
                password: null,
                X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
        }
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
