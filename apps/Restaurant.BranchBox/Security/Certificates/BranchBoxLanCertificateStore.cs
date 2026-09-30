using System.Security.Cryptography;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Packaging;

namespace Restaurant.BranchBox.Security.Certificates;

/// <summary>bkz. REST-331 Faz 4 - yönetilen LAN sertifikası döngüsünün kalıcı durumu.</summary>
public sealed class BranchBoxLanCertificateLocalState
{
    public string? HostName { get; set; }

    /// <summary>Bekleyen anahtarın genel anahtar özeti (SPKI SHA-256).</summary>
    public string? PendingPublicKeySha256 { get; set; }

    public DateTime? PendingCreatedAt { get; set; }

    /// <summary>Bekleyen anahtar için CSR'ın buluta son gönderildiği an.</summary>
    public DateTime? PendingSubmittedAt { get; set; }

    public string? ActiveThumbprint { get; set; }

    public DateTime? ActiveNotAfter { get; set; }

    public DateTime? ActivatedAt { get; set; }

    public DateTime? LastAttemptAt { get; set; }

    public DateTime? LastSuccessAt { get; set; }

    public string? ErrorCode { get; set; }

    public bool IsEnabled { get; set; }
}

/// <summary>
/// bkz. REST-331 Faz 4 - kutunun kendi ürettiği LAN anahtarlarının ve etkin sertifikanın dosyaları.
///
/// <para>
/// Yerleşim (<c>identity/lan-cert/</c>; kimlik dizini gibi yalnız servis hesabına açık):
/// <c>current/</c> etkin çift, <c>previous/</c> bir önceki çift (geri dönüş), <c>pending/</c>
/// CSR'ı gönderilmiş ama sertifikası henüz gelmemiş anahtar, <c>staging/</c> etkinleştirme ara
/// adımı. Özel anahtar bu dizinden hiç çıkmaz; buluta yalnız CSR gider.
/// </para>
///
/// <para>
/// <b>Etkinleştirme dizin değişimiyle yapılır</b>, dosya dosya değil: sertifika ile anahtar iki
/// ayrı dosyadır ve biri yenisi diğeri eskisiyken sunucu el sıkışamaz. Çift önce <c>staging/</c>'e
/// yazılır, sonra <c>current</c> → <c>previous</c> ve <c>staging</c> → <c>current</c> yeniden
/// adlandırılır. İki adımın arasında kesilirse <see cref="Recover"/> tamamlar.
/// </para>
/// </summary>
public sealed class BranchBoxLanCertificateStore
{
    public const string DirectoryName = "lan-cert";
    public const string CertificateFileName = "fullchain.pem";
    public const string KeyFileName = "privkey.pem";

    private readonly ILogger<BranchBoxLanCertificateStore> _logger;

    public BranchBoxLanCertificateStore(string rootDirectory, ILogger<BranchBoxLanCertificateStore> logger)
    {
        RootDirectory = rootDirectory;
        _logger = logger;
    }

    public string RootDirectory { get; }

    /// <summary>
    /// Kimlik dizininin altı: kurulum betiği o dizini yalnız servis hesabına açar; <c>config/</c>
    /// ise LocalService'e salt okunurdur (anahtar oraya yazılamaz).
    /// </summary>
    public static string PathFor(Cloud.BranchBoxPaths paths) => Path.Combine(paths.IdentityDirectory, DirectoryName);

    public string CurrentDirectory => Path.Combine(RootDirectory, "current");

    public string PreviousDirectory => Path.Combine(RootDirectory, "previous");

    /// <summary>
    /// İlk kurulumun kendinden imzalı geçici çifti (bkz. <see cref="BranchBoxCertificateProvider.EnsureBootstrapCertificate"/>).
    /// Döngünün dizin değişimlerine (<see cref="Recover"/>) KATILMAZ; yalnız son aday olarak sunulur.
    /// </summary>
    public string BootstrapDirectory => Path.Combine(RootDirectory, "bootstrap");

    private string PendingDirectory => Path.Combine(RootDirectory, "pending");

    private string StagingDirectory => Path.Combine(RootDirectory, "staging");

    private string StatePath => Path.Combine(RootDirectory, "state.json");

    private string PendingKeyPath => Path.Combine(PendingDirectory, KeyFileName);

    /// <summary>
    /// Yarım kalmış etkinleştirmeyi tamamlar. <c>current</c> yoksa önce <c>staging</c> (yeni çift
    /// tam yazılmıştı), o da yoksa <c>previous</c> geri alınır. Sağlayıcı ilk el sıkışmada çağırır.
    /// </summary>
    public void Recover()
    {
        if (Directory.Exists(CurrentDirectory))
        {
            return;
        }

        if (IsCompletePair(StagingDirectory))
        {
            Directory.Move(StagingDirectory, CurrentDirectory);
            _logger.LogWarning("Yarım kalan LAN sertifikası etkinleştirmesi tamamlandı.");
        }
        else if (IsCompletePair(PreviousDirectory))
        {
            Directory.Move(PreviousDirectory, CurrentDirectory);
            _logger.LogWarning("Etkin LAN sertifikası yoktu; bir önceki çifte dönüldü.");
        }
    }

    /// <summary>Yönetilen çiftin yolları (sertifika, anahtar); tam değilse null.</summary>
    public (string CertificatePath, string KeyPath)? GetPair(string directory) =>
        IsCompletePair(directory)
            ? (Path.Combine(directory, CertificateFileName), Path.Combine(directory, KeyFileName))
            : null;

    /// <summary>Yeni ECDSA P-256 anahtarı üretir ve bekleyen anahtar olarak yazar (öncekinin yerine).</summary>
    public ECDsa CreatePendingKey()
    {
        Directory.CreateDirectory(PendingDirectory);

        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        WriteAtomic(PendingKeyPath, key.ExportPkcs8PrivateKeyPem());
        return key;
    }

    public ECDsa? ReadPendingKey()
    {
        if (!File.Exists(PendingKeyPath))
        {
            return null;
        }

        try
        {
            var key = ECDsa.Create();
            key.ImportFromPem(File.ReadAllText(PendingKeyPath));
            return key;
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException or IOException)
        {
            // Bozuk anahtar yeniden üretilir; talep yeni anahtarla açılır.
            _logger.LogWarning("Bekleyen LAN anahtarı okunamadı: {ExceptionType}", exception.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Bekleyen anahtar + verilen zinciri etkin çift yapar; önceki etkin çift <c>previous</c> olur.
    /// Başarıdan sonra bekleyen anahtar silinir.
    /// </summary>
    public void Activate(string chainPem)
    {
        if (!File.Exists(PendingKeyPath))
        {
            throw new InvalidOperationException("Etkinleştirilecek bekleyen anahtar yok.");
        }

        if (Directory.Exists(StagingDirectory))
        {
            Directory.Delete(StagingDirectory, recursive: true);
        }

        Directory.CreateDirectory(StagingDirectory);
        File.Copy(PendingKeyPath, Path.Combine(StagingDirectory, KeyFileName));
        WriteAtomic(Path.Combine(StagingDirectory, CertificateFileName), chainPem);

        if (Directory.Exists(CurrentDirectory))
        {
            if (Directory.Exists(PreviousDirectory))
            {
                Directory.Delete(PreviousDirectory, recursive: true);
            }

            Directory.Move(CurrentDirectory, PreviousDirectory);
        }

        Directory.Move(StagingDirectory, CurrentDirectory);
        Directory.Delete(PendingDirectory, recursive: true);
    }

    public void DeletePendingKey()
    {
        if (Directory.Exists(PendingDirectory))
        {
            Directory.Delete(PendingDirectory, recursive: true);
        }
    }

    public async Task<BranchBoxLanCertificateLocalState> ReadStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await UpdateAgentFiles.ReadAsync<BranchBoxLanCertificateLocalState>(StatePath, cancellationToken)
                   ?? new BranchBoxLanCertificateLocalState();
        }
        catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException)
        {
            _logger.LogWarning("LAN sertifikası durumu okunamadı, boş durumla devam ediliyor: {ExceptionType}",
                exception.GetType().Name);
            return new BranchBoxLanCertificateLocalState();
        }
    }

    public Task SaveStateAsync(BranchBoxLanCertificateLocalState state, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(RootDirectory);
        return UpdateAgentFiles.WriteAtomicAsync(StatePath, state, cancellationToken);
    }

    public static string PublicKeySha256(ECDsa key)
    {
        var publicKey = System.Security.Cryptography.X509Certificates.PublicKey.CreateFromSubjectPublicKeyInfo(
            key.ExportSubjectPublicKeyInfo(), out _);
        return BranchBoxCertificateInspector.PublicKeySha256(publicKey);
    }

    private static bool IsCompletePair(string directory) =>
        File.Exists(Path.Combine(directory, CertificateFileName)) && File.Exists(Path.Combine(directory, KeyFileName));

    private static void WriteAtomic(string path, string content)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, path, overwrite: true);
    }
}
