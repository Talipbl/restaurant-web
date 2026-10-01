using System.Collections.Generic;

namespace Restaurant.Sync.Configuration
{
    /// <summary>
    /// bkz. REST-326 - yapılandırma kanalının iki tarafın da paylaştığı sabitleri.
    ///
    /// <para>
    /// Domain.Shared'de durmalarının sebebi somut: kapsam listesi hem BULUTTA (hangi satırlar
    /// pakete/snapshot'a girer) hem KUTUDA (hangi satırlar aynalanır, yani fazlası silinir)
    /// kullanılıyor. İki yerde ayrı yazılsaydı listeler ayrışır ve ayrışmanın belirtisi
    /// "kutuda silinmeyen ayar" gibi sessiz bir sapma olurdu.
    /// </para>
    /// </summary>
    public static class ConfigurationSyncConsts
    {
        /// <summary>
        /// Kanalın sözleşme sürümü. Kutu her istekte gönderir; bulut desteklemediği bir sürüm
        /// görürse snapshot üretmez ve <c>ProtocolMismatch</c> döner (eski kutular güvenli
        /// biçimde ayırt edilir - ana Story'nin "geriye uyumluluk" gereği).
        /// </summary>
        public const int ProtocolVersion = 1;

        /// <summary>ABP'nin kiracı düzeyi setting/feature sağlayıcı adı.</summary>
        public const string TenantProviderName = "T";

        /// <summary>
        /// Kanala girebilen setting grupları: yalnız bizim modüllerimizin davranış anahtarları.
        /// Kiracı ayarları arasında sır olabilir (ör. e-posta parolası) — çalınan bir kutu
        /// onları taşımamalı. Yeni bir modül setting grubu eklerse buraya BİLİNÇLİ olarak eklenir.
        ///
        /// <para>
        /// Aynı liste başlangıç paketinde de kullanılır (bkz. <c>BootstrapExportDefinitions</c>):
        /// paketle inen ayar kümesi ile sürekli kanalla inen küme AYNI olmak zorunda, yoksa
        /// aktivasyondan sonraki ilk senkron paketle gelen bir ayarı "fazlalık" sayıp silerdi.
        /// </para>
        /// </summary>
        public static readonly IReadOnlyList<string> SettingNamePrefixes = new[]
        {
            "Devices.", "Inventory.", "Order.", "Product.", "Recipe.", "Shared."
        };

        /// <summary>Ayar adının kanal kapsamına girip girmediği. Tek karşılaştırma noktası.</summary>
        public static bool IsInScope(string? settingName)
        {
            if (string.IsNullOrWhiteSpace(settingName))
            {
                return false;
            }

            foreach (var prefix in SettingNamePrefixes)
            {
                if (settingName!.StartsWith(prefix, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
