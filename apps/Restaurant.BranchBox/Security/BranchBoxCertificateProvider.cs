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
    /// (geri dönüş) → yapılandırılmış yol (elle kurulmuş sertifika) → ilk kurulumun kendinden
    /// imzalı geçici çifti (<see cref="EnsureBootstrapCertificate"/>). Yüklenemeyen aday bir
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

        if (_managedStore?.GetPair(_managedStore.BootstrapDirectory) is { } bootstrap)
        {
            yield return bootstrap;
        }
    }

    /// <summary>
    /// İlk kurulumun kilitlenmesini çözer: hiçbir sertifika adayı yoksa kendinden imzalı geçici bir
    /// çift üretir (<c>identity/lan-cert/bootstrap/</c>).
    ///
    /// <para>
    /// Sertifikasız kutu TLS veremez; updater'ın <c>https://127.0.0.1:8443/health</c> kontrolü de
    /// TLS ister. Yani ilk kurulum her zaman "sağlıksız" okunur ve geri alınır — oysa yönetilen
    /// sertifikayı getirecek olan enrollment ve CSR döngüsü ancak kutu çalışırken yürür. Geçici
    /// çift bu döngüyü kırar: health TLS üzerinden okunur, kutu buluta kaydolur, yönetilen ya da
    /// elle kurulmuş sertifika geldiği anda (aday sırasında önde oldukları için) onun yerini alır.
    /// Terminaller geçici sertifikada tarayıcı uyarısı görür; bu bilinçli, kalıcı çözüm değildir.
    /// </para>
    /// <para>
    /// Başka bir aday varsa hiçbir şey yapmaz: elle kurulmuş ya da yönetilen sertifika hiçbir
    /// zaman kendinden imzalıyla gölgelenmez. Süresi dolmaya yakın geçici çift yenilenir.
    /// </para>
    /// </summary>
    /// <returns>Yeni bir geçici çift yazıldıysa <c>true</c>.</returns>
    public bool EnsureBootstrapCertificate(DateTime utcNow)
    {
        if (_managedStore == null)
        {
            return false;
        }

        lock (_gate)
        {
            var bootstrap = _managedStore.GetPair(_managedStore.BootstrapDirectory);
            var otherCandidate = GetCandidates().Any(candidate =>
                candidate != bootstrap
                && File.Exists(candidate.CertificatePath)
                && File.Exists(candidate.KeyPath));
            if (otherCandidate)
            {
                return false;
            }

            if (bootstrap is { } existing && !NeedsBootstrapRenewal(existing.CertificatePath, utcNow))
            {
                return false;
            }

            WriteBootstrapPair(_managedStore.BootstrapDirectory, utcNow);
            _logger.LogWarning(
                "BranchBox LAN sertifikası yok; kendinden imzalı geçici sertifika üretildi: {Directory}. " +
                "Terminaller yönetilen ya da elle kurulmuş sertifika gelene kadar tarayıcı uyarısı görür.",
                _managedStore.BootstrapDirectory);
            return true;
        }
    }

    private bool NeedsBootstrapRenewal(string certificatePath, DateTime utcNow)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificateFromFile(certificatePath);
            return certificate.NotAfter.ToUniversalTime() <= utcNow.AddDays(_options.CertificateExpiryWarningDays);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return true;
        }
    }

    /// <summary>
    /// Çift önce yan dizine yazılır, sonra yeniden adlandırılır: yarım yazılmış bir anahtar ile
    /// sertifikanın aynı anda aday olarak görülmemesi için (yönetilen döngüdeki staging deseni).
    /// </summary>
    private static void WriteBootstrapPair(string directory, DateTime utcNow)
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=Restaurant BranchBox (geçici)",
            key,
            System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);

        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddDnsName(Environment.MachineName);
        san.AddIpAddress(System.Net.IPAddress.Loopback);
        san.AddIpAddress(System.Net.IPAddress.IPv6Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
            critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            [new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1")],
            critical: false));

        var notBefore = new DateTimeOffset(utcNow, TimeSpan.Zero).AddMinutes(-5);
        using var certificate = request.CreateSelfSigned(notBefore, notBefore.AddYears(2));

        var staging = directory + ".tmp";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        File.WriteAllText(
            Path.Combine(staging, Certificates.BranchBoxLanCertificateStore.CertificateFileName),
            certificate.ExportCertificatePem());
        File.WriteAllText(
            Path.Combine(staging, Certificates.BranchBoxLanCertificateStore.KeyFileName),
            key.ExportPkcs8PrivateKeyPem());

        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        Directory.Move(staging, directory);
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
