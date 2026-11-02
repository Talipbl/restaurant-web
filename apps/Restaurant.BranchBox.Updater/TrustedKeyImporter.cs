using Restaurant.Devices.Packaging;

namespace Restaurant.BranchBox.Updater;

/// <summary>
/// Anahtar değişimi (spec 0019, ADR 0020): imzalı sürüm paketi <c>trusted-keys/</c> altında depodaki
/// açık anahtarları taşır. Güncelleme SAĞLIKLI bittikten sonra kutunun bilmediği anahtarlar
/// <c>config/update-keys</c>'e eklenir; böylece yeni anahtarla imzalanan sonraki paket kutuya elle
/// gidilmeden kabul edilir.
///
/// Yalnız ekler: var olan dosya değiştirilmez, hiçbir anahtar silinmez. Paket zaten doğrulanmış
/// imzanın kapsamında olduğundan anahtarlar güvenilir kaynaktan gelir.
/// </summary>
public static class TrustedKeyImporter
{
    public const string FolderName = "trusted-keys";

    /// <summary>Yalnız <see cref="UpdatePhase.Healthy"/> güncellemeden sonra ekler; geri alınan sürüm anahtar bırakmaz.</summary>
    public static IReadOnlyList<string> ImportAfterUpdate(BranchBoxUpdateState state, string signingKeysPath) =>
        state.Phase == UpdatePhase.Healthy && state.ReleasePath != null
            ? Import(state.ReleasePath, signingKeysPath)
            : [];

    /// <summary>Eklenen anahtar kimliklerini döndürür.</summary>
    public static IReadOnlyList<string> Import(string releasePath, string signingKeysPath)
    {
        var source = Path.Combine(releasePath, FolderName);
        if (!Directory.Exists(source))
        {
            return [];
        }

        Directory.CreateDirectory(signingKeysPath);
        var imported = new List<string>();
        foreach (var file in Directory.EnumerateFiles(source, "*.pem"))
        {
            var keyId = Path.GetFileNameWithoutExtension(file);
            var target = Path.Combine(signingKeysPath, keyId + ".pem");
            if (!DirectorySigningKeyStore.IsValidKeyId(keyId) || File.Exists(target))
            {
                continue;
            }

            var content = File.ReadAllText(file);
            if (content.Contains("PRIVATE KEY", StringComparison.Ordinal))
            {
                continue;
            }

            File.WriteAllText(target, content);
            imported.Add(keyId);
        }

        return imported;
    }
}
