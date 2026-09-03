using Restaurant.Products.Constants;
using Restaurant.Products.Enums;
using System;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-282 - bir ProductVariant'ın satış/tedarikçi barkodu. ProductVariantPrice ile AYNI
    /// desende ayrı bir aggregate root: bir varyantın barkod sayısı sınırsızdır ve barkod ekleme/
    /// kaldırma varyantın kendisini yüklemeyi gerektirmez.
    ///
    /// İKİ DEĞER TUTULUR: <see cref="Value"/> kullanıcının girdiği hâldir (ekranda o gösterilir),
    /// <see cref="NormalizedValue"/> ise arama ve benzersizlik anahtarıdır. Ayrım şart, çünkü aynı
    /// fiziksel barkod okuyucu ayarına göre farklı yazılabiliyor: UPC-A (12 hane) başına sıfır
    /// eklenmiş hâliyle EAN-13'tür, aynı ürün bazen "012345678905" bazen "0012345678905" gelir.
    /// Normalizasyon sayısal barkodları GTIN-14'e (14 haneye) sıfırla doldurarak bu üç türü tek bir
    /// kanonik değere indirir - soldan sıfır eklemek GTIN kontrol hanesi hesabını DEĞİŞTİRMEZ
    /// (ağırlıklar sağdan atanır, eklenen sıfırlar toplama katkı vermez), bu yüzden güvenlidir.
    ///
    /// Büyük harfe çevirme <see cref="string.ToUpperInvariant"/> ile UYGULAMADA yapılır, SQL
    /// UPPER()'a BIRAKILMAZ: Türkçe collation'da SQL UPPER('i') → 'İ' üretir ve .NET tarafıyla
    /// uyuşmaz; benzersizlik index'i normalize edilmiş kolonun ÜZERİNDE olduğu için normalizasyonun
    /// tek kaynağı burasıdır.
    /// </summary>
    public class ProductBarcode : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ProductVariantId { get; private set; }

        /// <summary>Kullanıcının girdiği/okuyucunun ürettiği ham değer - ekranda bu gösterilir.</summary>
        public string Value { get; private set; }

        /// <summary>Arama ve benzersizlik anahtarı (bkz. <see cref="Normalize"/>). Unique index bu kolondadır.</summary>
        public string NormalizedValue { get; private set; }

        public BarcodeType Type { get; private set; }

        /// <summary>
        /// Bu barkod okutulduğunda sepete eklenecek varyant adedi. Tekil satış barkodunda 1, koli/
        /// paket barkodunda koli içi adet (ör. 24'lü kola kolisi → 24). Sıfır veya negatif olamaz.
        /// </summary>
        public decimal UnitMultiplier { get; private set; }

        /// <summary>Varyantın asıl barkodu mu (etiket basımı ve gösterim için). Varyant başına en fazla bir tane - bkz. ProductManager.</summary>
        public bool IsPrimary { get; private set; }

        /// <summary>Pasif barkod satış aramasında DÖNMEZ ve benzersizlik index'ine dahil değildir (aynı değer başka varyanta atanabilir).</summary>
        public bool IsActive { get; private set; }

        public Guid? TenantId { get; set; }

        protected ProductBarcode() { }

        public ProductBarcode(
            Guid id,
            Guid productVariantId,
            string value,
            BarcodeType type,
            decimal unitMultiplier = 1m,
            bool isPrimary = false
        ) : base(id)
        {
            ProductVariantId = productVariantId;
            SetValue(value, type);
            SetUnitMultiplier(unitMultiplier);
            IsPrimary = isPrimary;
            IsActive = true;
        }

        public void SetValue(string value, BarcodeType type)
        {
            value = Check.NotNullOrWhiteSpace(value, nameof(value), ProductBarcodeConsts.MaxValueLength).Trim();

            var normalized = Normalize(value);
            if (normalized.Length == 0)
            {
                throw new BusinessException(ProductErrorCodes.InvalidBarcodeValue)
                    .WithData("Value", value);
            }

            EnsureValueMatchesType(value, type);

            Value = value;
            NormalizedValue = normalized;
            Type = type;
        }

        public void SetUnitMultiplier(decimal unitMultiplier)
        {
            if (unitMultiplier <= 0)
            {
                throw new BusinessException(ProductErrorCodes.BarcodeUnitMultiplierMustBePositive)
                    .WithData("UnitMultiplier", unitMultiplier);
            }

            UnitMultiplier = unitMultiplier;
        }

        /// <summary>Yalnızca ProductManager tarafından çağrılır - varyantın diğer barkodlarının IsPrimary'si orada temizlenir.</summary>
        internal void MarkAsPrimary()
        {
            IsPrimary = true;
        }

        internal void ClearPrimary()
        {
            IsPrimary = false;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        /// <summary>
        /// Aramada ve benzersizlik kontrolünde kullanılan kanonik biçim: boşluk/tire atılır, büyük
        /// harfe çevrilir (invariant), yalnızca rakamdan oluşuyorsa GTIN-14'e sıfırla doldurulur.
        /// Sayısal olmayan değerler (Code128/Internal) doldurulmaz.
        /// </summary>
        public static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var cleaned = new string(value.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray())
                .ToUpperInvariant();

            if (cleaned.Length == 0)
            {
                return string.Empty;
            }

            return IsAllDigits(cleaned) && cleaned.Length < GtinLength
                ? cleaned.PadLeft(GtinLength, '0')
                : cleaned;
        }

        /// <summary>
        /// Uzunluğa bakarak sayısal türü çıkarır; çıkaramazsa Internal döner. Kullanıcıya tür
        /// seçtirmemek için (yanlış tür seçimi gereksiz bir hata kaynağı) AppService bunu kullanır -
        /// Code128 gibi serbest sembolojiler veri bakılarak Internal'dan AYIRT EDİLEMEZ, o yüzden
        /// çağıran açıkça belirtmek isterse türü kendisi geçer.
        /// </summary>
        public static BarcodeType DetectType(string? value)
        {
            var cleaned = new string((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());

            if (!IsAllDigits(cleaned))
            {
                return BarcodeType.Internal;
            }

            return cleaned.Length switch
            {
                8 => BarcodeType.Ean8,
                12 => BarcodeType.UpcA,
                13 => BarcodeType.Ean13,
                _ => BarcodeType.Internal
            };
        }

        /// <summary>GTIN mod-10 kontrol hanesi. Normalize edilmiş (14 haneye doldurulmuş) değer üzerinde çalışır.</summary>
        public static bool HasValidGtinChecksum(string? value)
        {
            var normalized = Normalize(value);
            if (normalized.Length != GtinLength || !IsAllDigits(normalized))
            {
                return false;
            }

            var sum = 0;
            // Ağırlıklar sağdan sola 3,1,3,1... - kontrol hanesi (en sağdaki) toplama dahil edilmez.
            for (var i = 0; i < GtinLength - 1; i++)
            {
                var digit = normalized[GtinLength - 2 - i] - '0';
                sum += i % 2 == 0 ? digit * 3 : digit;
            }

            var checkDigit = (10 - sum % 10) % 10;
            return checkDigit == normalized[GtinLength - 1] - '0';
        }

        private static void EnsureValueMatchesType(string value, BarcodeType type)
        {
            var expectedLength = type switch
            {
                BarcodeType.Ean8 => 8,
                BarcodeType.UpcA => 12,
                BarcodeType.Ean13 => 13,
                _ => (int?)null
            };

            if (expectedLength == null)
            {
                // Code128/Internal - serbest metin, doğrulanacak kontrol hanesi yok.
                return;
            }

            var cleaned = new string(value.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());

            if (cleaned.Length != expectedLength || !IsAllDigits(cleaned))
            {
                throw new BusinessException(ProductErrorCodes.InvalidBarcodeLength)
                    .WithData("Value", value)
                    .WithData("Type", type.ToString())
                    .WithData("ExpectedLength", expectedLength.Value);
            }

            if (!HasValidGtinChecksum(cleaned))
            {
                throw new BusinessException(ProductErrorCodes.InvalidBarcodeChecksum)
                    .WithData("Value", value)
                    .WithData("Type", type.ToString());
            }
        }

        private static bool IsAllDigits(string value)
        {
            return value.Length > 0 && value.All(char.IsDigit);
        }

        private const int GtinLength = 14;
    }
}
