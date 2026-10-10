using System;
using System.Globalization;
using System.Text;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Stok partisinin (<see cref="StockBatch"/>) kimliği. Parti kutuda ve bulutta ayrı ayrı oluşur:
    /// mal kabulde komut bulutta yeniden çalışınca, partisiz tüketimde kutudan gelen stok hareketi
    /// bulutta uygulanınca. Kimlik rastgele olsaydı hareketin gösterdiği parti bulutta bulunmazdı.
    /// Kimlik bu yüzden stok kartı, parti numarası ve son kullanma gününden RFC 4122 sürüm 5 ile türetilir.
    /// </summary>
    public static class StockBatchId
    {
        // Sabit ad alanı: değişirse yeni partiler eski kutularla farklı kimlik alır.
        private static readonly Guid Namespace = Guid.Parse("8d3e61b2-7c4a-4e19-b5f0-2a9c6d8e1f37");

        /// <summary>
        /// Son kullanma tarihinin yalnız günü kullanılır: tarih iki tarafa farklı saat ya da tür
        /// bilgisiyle ulaşabilir, gün aynıdır.
        /// </summary>
        public static Guid Create(Guid ingredientId, string? batchNumber, DateTime? expirationDate)
        {
            var text = $"{batchNumber ?? string.Empty}\n{expirationDate?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? string.Empty}";
            var textBytes = Encoding.UTF8.GetBytes(text);
            var name = new byte[16 + textBytes.Length];
            ingredientId.TryWriteBytes(name.AsSpan(0, 16), bigEndian: true, out _);
            textBytes.CopyTo(name, 16);
            return IngredientStockCardId.CreateVersion5(Namespace, name);
        }
    }
}
