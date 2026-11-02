using System.Text;

namespace Restaurant.Devices.Rollout
{
    /// <summary>
    /// Kutu kurulum paketinin dosya adı. Ad yalnız ASCII harf, rakam, tire ve nokta taşır: bazı
    /// arşiv araçları ve Windows'un eski "sıkıştırılmış klasör" açıcısı ASCII dışı adları bozar.
    /// </summary>
    public static class BranchBoxInstallPackageNaming
    {
        public const string FileNamePrefix = "BranchBox-Installer";

        public static string GetFileName(string boxName, string version) =>
            $"{FileNamePrefix}-{ToFileNamePart(boxName)}-{version}.zip";

        /// <summary>
        /// Türkçe harfler ASCII karşılığına, kalan ASCII harf/rakam dışı karakterler tireye çevrilir;
        /// ardışık tireler teke iner, baştaki ve sondaki tire atılır. Sonuç boşsa "kutu" döner.
        /// </summary>
        public static string ToFileNamePart(string boxName)
        {
            var builder = new StringBuilder(boxName.Length);
            foreach (var character in boxName)
            {
                var mapped = character switch
                {
                    'ç' => 'c', 'Ç' => 'C',
                    'ğ' => 'g', 'Ğ' => 'G',
                    'ı' => 'i', 'İ' => 'I',
                    'ö' => 'o', 'Ö' => 'O',
                    'ş' => 's', 'Ş' => 'S',
                    'ü' => 'u', 'Ü' => 'U',
                    _ => character
                };

                if (mapped is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
                {
                    builder.Append(mapped);
                }
                else if (builder.Length > 0 && builder[^1] != '-')
                {
                    builder.Append('-');
                }
            }

            var result = builder.ToString().TrimEnd('-');
            return result.Length > 0 ? result : "kutu";
        }
    }
}
