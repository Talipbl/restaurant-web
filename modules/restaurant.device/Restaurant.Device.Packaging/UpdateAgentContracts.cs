using System.Text.Json;

namespace Restaurant.Devices.Packaging;

/// <summary>
/// bkz. REST-331 - kutunun (LocalService) yetkili UpdateAgent'a bıraktığı kurulum İSTEĞİ.
///
/// <para>
/// <b>Güven sınırı:</b> dosya kutunun yazabildiği dizindedir; yani içeriği ele geçirilmiş bir
/// kutunun yazdığı kadar güvenilirdir. Agent bu dosyaya yalnız "hangi paketi, hangi koşulda"
/// sorusu için bakar: paket yolunun paket dizininin içinde olduğunu, özetini, İMZASINI ve sürüm
/// uyumluluğunu KENDİSİ yeniden doğrular. Kötü niyetli bir istek en fazla, zaten imzalı ve
/// uyumlu bir paketin kurulmasını isteyebilir.
/// </para>
/// </summary>
public sealed record UpdateAgentRequest
{
    public const int CurrentVersion = 1;

    public int ContractVersion { get; init; } = CurrentVersion;

    /// <summary>Bulut teslimat sırası; agent aynı sıradaki isteği ikinci kez uygulamaz.</summary>
    public required long Sequence { get; init; }

    public required string TargetVersion { get; init; }

    /// <summary>Paket dosyasının ADI (yol değil); agent onu kendi bildiği paket dizininde arar.</summary>
    public required string PackageFileName { get; init; }

    public required string PackageSha256 { get; init; }

    public bool IsSecurityRequired { get; init; }

    public DateTime? ApplyDeadline { get; init; }

    public required string MaintenanceWindowStart { get; init; }

    public required string MaintenanceWindowEnd { get; init; }

    public required string TimeZone { get; init; }

    /// <summary>Bu istek bu andan sonra kuruluma BAŞLATILMAZ; kutu önce hedefini tazelemeli.</summary>
    public required DateTime ExpiresAt { get; init; }

    public required DateTime CreatedAt { get; init; }
}

public enum UpdateAgentOutcome
{
    Applying = 1,
    Healthy = 2,
    RolledBack = 3,
    Failed = 4,

    /// <summary>Agent isteği hiç başlatmadı (imza, uyumluluk, süresi geçmiş istek…).</summary>
    Rejected = 5,

    /// <summary>Açık kasa oturumu yüzünden kurulum yapılmadı; bir sonraki uygun anda yeniden denenir.</summary>
    Deferred = 6
}

/// <summary>
/// bkz. REST-331 Faz 3 - agent'ın bildirdiği hata kodları. Paket doğrulama kodları kutununkilerle
/// AYNI değerdedir (<c>BranchBoxRolloutErrorCodes</c>): bulut aynı arızayı hangi tarafın
/// yakaladığından bağımsız aynı kodla görmeli.
/// </summary>
public static class UpdateAgentErrorCodes
{
    public const string PackageHashMismatch = "Rollout:PackageHashMismatch";
    public const string SignatureInvalid = "Rollout:SignatureInvalid";
    public const string SigningKeyMissing = "Rollout:SigningKeyMissing";
    public const string VersionMismatch = "Rollout:VersionMismatch";
    public const string Incompatible = "Rollout:Incompatible";

    /// <summary>İstek dosyası sözleşmeye uymuyor (sürüm, paket adı).</summary>
    public const string InvalidRequest = "Agent:InvalidRequest";

    public const string PackageMissing = "Agent:PackageMissing";

    public const string UpdaterTimeout = "Agent:UpdaterTimeout";

    /// <summary>Kurulum başarısız oldu, önceki sürüm geri yüklendi.</summary>
    public const string UpdaterRolledBack = "Updater:RolledBack";

    /// <summary>Kurulum başarısız oldu ve güvenli dönüş yapılamadı: kutu müdahale bekliyor.</summary>
    public const string UpdaterFailed = "Updater:Failed";
}

/// <summary>bkz. REST-331 - agent'ın istek için yazdığı sonuç; kutu bunu buluta bildirir.</summary>
public sealed record UpdateAgentStatus
{
    public required long Sequence { get; init; }

    public required string TargetVersion { get; init; }

    public required UpdateAgentOutcome Outcome { get; init; }

    /// <summary>Makinece okunabilir kod (<c>BranchBoxRolloutErrorCodes</c> ya da updater kodu).</summary>
    public string? ErrorCode { get; init; }

    public required DateTime UpdatedAt { get; init; }
}

/// <summary>
/// bkz. REST-331 Faz 3 - updater'ın <c>apply</c> çıkış kodları. Agent sonucu metinden değil
/// koddan okur: "açık kasa yüzünden ertelendi" ile "sağlık kontrolünde geri alındı" aynı
/// sayılırsa, gün içinde kasası açık her kutu dağıtım planını yanlışlıkla durdururdu.
/// </summary>
public static class UpdaterExitCodes
{
    public const int Success = 0;

    /// <summary>Başarısız ve eski sürüme DÖNÜLEMEDİ ya da dönüş hiç başlamadı; müdahale ister.</summary>
    public const int Failed = 1;

    public const int Usage = 2;

    /// <summary>Açık kasa oturumu var: kurulum yapılmadı (ya da güvenle geri alındı); sonra yeniden denenir.</summary>
    public const int Deferred = 3;

    /// <summary>Kurulum başarısız oldu ve önceki sürüm (DB yedeği dâhil) geri yüklendi.</summary>
    public const int RolledBack = 4;
}

/// <summary>İstek/durum dosyalarının yerleşimi ve atomik yazımı; kutu ve agent aynı kuralı kullanır.</summary>
public static class UpdateAgentFiles
{
    public const string RequestFileName = "apply-request.json";

    public const string StatusFileName = "apply-status.json";

    public const string PackagesDirectoryName = "packages";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task WriteAtomicAsync<T>(string path, T value, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions), cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    public static async Task<T?> ReadAsync<T>(string path, CancellationToken cancellationToken = default)
        where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
    }
}
