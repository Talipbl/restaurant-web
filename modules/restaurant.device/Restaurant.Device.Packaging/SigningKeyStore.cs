using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Restaurant.Devices.Packaging;

public interface ISigningKeyStore
{
    /// <summary>Manifestin bildirdiği kimliğe karşılık gelen doğrulama anahtarını yükler.</summary>
    RSA Load(string signingKeyId);
}

/// <summary>
/// Kutunun kabul ettiği imzalama anahtarları: <c>&lt;keyId&gt;.pem</c> adıyla tek bir dizinde.
///
/// Anahtar manifestteki <c>SigningKeyId</c>'den SEÇİLİR; böylece manifestte yazan kimlik ile paketi
/// doğrulayan anahtar bağlanır. Yanlış kimlik bildiren paket ya anahtar bulamaz ya da bulduğu
/// anahtarla imzası tutmaz.
///
/// Dizinin kendisi beyaz listedir; ayrı bir "kabul edilen kimlikler" listesi tutulmaz, çünkü iki
/// listenin ayrışması sessiz bir kabul/ret hatası olurdu. Rotasyon böyle çalışır: yeni anahtar
/// dizine eklenir, iki anahtar bir süre yan yana durur, eski anahtar sonra silinir. Tek sabit
/// anahtarla kutu yeni anahtarla imzalı paketi tanıyamaz ve rotasyon kilitlenirdi.
/// </summary>
public sealed class DirectorySigningKeyStore : ISigningKeyStore
{
    /// <summary>
    /// keyId aynı zamanda bir dosya adı olduğu için biçimi dar tutulur: dizin dışına çıkmayı
    /// (<c>..</c>, ayraçlar, sürücü harfi) baştan imkânsız kılar.
    /// </summary>
    private static readonly Regex KeyIdPattern = new(
        "^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly string _directory;

    public DirectorySigningKeyStore(string directory)
    {
        _directory = Path.GetFullPath(directory);
    }

    public RSA Load(string signingKeyId)
    {
        EnsureValidKeyId(signingKeyId);

        var keyPath = Path.Combine(_directory, signingKeyId + ".pem");
        if (!File.Exists(keyPath))
        {
            throw new CryptographicException(
                $"Paketi imzalayan anahtar bu kutuda tanımlı değil: {signingKeyId}.");
        }

        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(File.ReadAllText(keyPath));
            return rsa;
        }
        catch
        {
            rsa.Dispose();
            throw;
        }
    }

    /// <summary>Kurulumun anahtarsız kalmadığını açılışta söyler; ilk paket gelene kadar beklemez.</summary>
    public void EnsureAnyKeyExists()
    {
        if (!Directory.Exists(_directory) ||
            !Directory.EnumerateFiles(_directory, "*.pem").Any())
        {
            throw new InvalidOperationException(
                $"Paket doğrulama anahtarı bulunamadı: {_directory}. En az bir <keyId>.pem gerekir.");
        }
    }

    private static void EnsureValidKeyId(string signingKeyId)
    {
        if (string.IsNullOrWhiteSpace(signingKeyId) || !KeyIdPattern.IsMatch(signingKeyId))
        {
            throw new InvalidDataException($"Geçersiz imzalama anahtarı kimliği: {signingKeyId}.");
        }
    }
}
