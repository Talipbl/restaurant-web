using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Rollout
{
    /// <summary>
    /// "Yeni Sürüm Yükle"ye gelen zipi okur. Zip genel kurulum paketiyse (kökte içerik listesi
    /// var) liste zipin dosyalarıyla birebir karşılaştırılır ve içindeki imzalı sürüm zipi
    /// <see cref="BranchBoxReleasePackageReader"/>'dan geçer; değilse zip doğrudan sürüm zipi sayılır
    /// (bugünkü yol, kurulum paketi olmaz).
    ///
    /// <para>
    /// Liste kutudaki kurulumun bütünlük kontrolüyle (<c>Get-PaketButunlukHatalari</c>) aynı
    /// biçimdedir; bulutun kabul ettiği paket kutuda da geçer. Bulut ek olarak listede OLMAYAN
    /// girdiyi de reddeder: kutu fazladan dosyaya bakmaz, ama bulutun sakladığı paket bütün
    /// kutulara dağıtılır.
    /// </para>
    /// </summary>
    public class BranchBoxInstallerPackageReader : ITransientDependency
    {
        private readonly BranchBoxReleasePackageReader _releaseReader;
        private readonly ILogger<BranchBoxInstallerPackageReader> _logger;

        public BranchBoxInstallerPackageReader(
            BranchBoxReleasePackageReader releaseReader,
            ILogger<BranchBoxInstallerPackageReader> logger)
        {
            _releaseReader = releaseReader;
            _logger = logger;
        }

        public virtual async Task<BranchBoxUploadedPackage> ReadAsync(Stream source, CancellationToken cancellationToken = default)
        {
            var bytes = await BranchBoxReleasePackageReader.ReadBoundedAsync(source, cancellationToken);

            byte[]? releaseBytes;
            try
            {
                releaseBytes = ExtractRelease(bytes);
            }
            catch (InvalidDataException exception)
            {
                // Zip değilse sürüm okuyucusu aynı hatayı tek kodla verir.
                _logger.LogWarning(exception, "Yüklenen dosya zip olarak açılamadı.");
                releaseBytes = null;
            }

            if (releaseBytes == null)
            {
                return new BranchBoxUploadedPackage(await _releaseReader.ReadAsync(bytes, cancellationToken), null, null);
            }

            var release = await _releaseReader.ReadAsync(releaseBytes, cancellationToken);
            var installerSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

            return new BranchBoxUploadedPackage(release, bytes, installerSha256);
        }

        /// <summary>Genel kurulum paketi değilse null; paketse içerik listesini doğrulayıp sürüm zipini döner.</summary>
        private byte[]? ExtractRelease(byte[] bytes)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);

            var contentsList = archive.GetEntry(BranchBoxRolloutConsts.InstallerContentsListEntry);
            if (contentsList == null)
            {
                return null;
            }

            var expected = ReadContentsList(contentsList);
            var files = archive.Entries
                .Where(x => x.Name.Length > 0 && x.FullName != BranchBoxRolloutConsts.InstallerContentsListEntry)
                .ToList();

            if (files.Count != expected.Count)
            {
                throw Invalid("İçerik listesi {Expected} dosya, zip {Actual} dosya taşıyor.", expected.Count, files.Count);
            }

            foreach (var file in files)
            {
                if (!expected.TryGetValue(file.FullName, out var sha256))
                {
                    throw Invalid("Listede olmayan girdi: {Entry}.", file.FullName);
                }

                using var stream = file.Open();
                if (!string.Equals(Convert.ToHexString(SHA256.HashData(stream)), sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw Invalid("Değişmiş dosya: {Entry}.", file.FullName);
                }
            }

            var releases = files
                .Where(x => x.FullName.StartsWith(BranchBoxRolloutConsts.InstallerReleaseFolder, StringComparison.Ordinal)
                            && x.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (releases.Count != 1)
            {
                throw Invalid("Pakette {Count} sürüm zipi var; tam bir tane olmalı.", releases.Count);
            }

            using var releaseStream = releases[0].Open();
            using var buffer = new MemoryStream();
            releaseStream.CopyTo(buffer);
            return buffer.ToArray();
        }

        private Dictionary<string, string> ReadContentsList(ZipArchiveEntry entry)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                // "<64 hex>  <göreli yol>"; build-installer.ps1 Get-PaketIcerigiSatirlari ile aynı biçim.
                if (line.Length < 67 || line[64] != ' ' || line[65] != ' '
                    || !line.AsSpan(0, 64).ToString().All(Uri.IsHexDigit)
                    || !result.TryAdd(line.Substring(66), line.Substring(0, 64)))
                {
                    throw Invalid("İçerik listesinde bozuk satır.");
                }
            }

            return result;
        }

        private BusinessException Invalid(string message, params object[] args)
        {
            _logger.LogWarning("Genel kurulum paketi reddedildi: " + message, args);
            return new BusinessException(DevicesErrorCodes.RolloutInvalidInstallerPackage);
        }
    }

    /// <summary>Yüklenen paket: doğrulanmış sürüm ve — genel kurulum paketiyse — paketin kendisi.</summary>
    public sealed record BranchBoxUploadedPackage(
        BranchBoxReleasePackage Release,
        byte[]? InstallerContent,
        string? InstallerSha256);
}
