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
    /// Ürün varyantına ait satış ve tedarikçi barkodlarını temsil eder. Arama ve benzersizlik kontrolü normalize edilmiş değer üzerinden yürütülür.
    /// </summary>
    public class ProductBarcode : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid ProductVariantId { get; private set; }

        /// <summary>Kullanıcının girdiği veya okuyucudan gelen ham barkod değeri.</summary>
        public string Value { get; private set; }

        /// <summary>Arama ve benzersizlik kontrolünde kullanılan normalize edilmiş barkod değeri.</summary>
        public string NormalizedValue { get; private set; }

        public BarcodeType Type { get; private set; }

        /// <summary>
        /// Barkod okutulduğunda sepete eklenecek varyant adedi. Tekil ürünlerde 1, koli ve paket barkodlarında koli içi adettir.
        /// </summary>
        public decimal UnitMultiplier { get; private set; }

        /// <summary>Varyantın etiket basımı ve gösterimde kullanılan birincil barkodu olup olmadığını belirtir.</summary>
        public bool IsPrimary { get; private set; }

        /// <summary>Barkodun aktif olup olmadığını belirtir. Pasif barkodlar satış aramasında dönmez.</summary>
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

        /// <summary>Barkodu varyantın birincil barkodu olarak işaretler.</summary>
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
        /// Barkod değerini boşlukları temizleyerek ve sayısal barkodları GTIN standartlarına uygun biçimlendirerek normalize eder.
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
        /// Barkod karakter uzunluğuna göre sayısal barkod türünü tespit eder. Uygun tür bulunamazsa dahili tür döner.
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

        /// <summary>GTIN standartlarındaki mod-10 kontrol hanesini doğrular.</summary>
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
