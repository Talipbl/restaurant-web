using System;
using System.Security.Cryptography;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Şube stok kartının (<see cref="Ingredient"/>) kimliği. Kart ilk hareketle kutuda ve bulut
    /// replay'inde AYRI AYRI oluşur; kimlik rastgele olsaydı iki taraf farklı kart üretir, kartı
    /// kimliğiyle taşıyan komut bulutta tutmaz ve replay kalıcı reddedilirdi (bkz. REST-345).
    /// Kimlik bu yüzden (kiracı, tanım, şube) üçlüsünden RFC 4122 sürüm 5 ile türetilir.
    /// </summary>
    public static class IngredientStockCardId
    {
        // Sabit ad alanı: değişirse yeni kartlar eski kutularla farklı kimlik alır.
        private static readonly Guid Namespace = Guid.Parse("4f0c2a7e-3b8d-4f61-9a2e-5d7c1b6e8a90");

        public static Guid Create(Guid? tenantId, Guid ingredientDefinitionId, Guid organizationUnitId)
        {
            var name = new byte[48];
            (tenantId ?? Guid.Empty).TryWriteBytes(name.AsSpan(0, 16), bigEndian: true, out _);
            ingredientDefinitionId.TryWriteBytes(name.AsSpan(16, 16), bigEndian: true, out _);
            organizationUnitId.TryWriteBytes(name.AsSpan(32, 16), bigEndian: true, out _);
            return CreateVersion5(Namespace, name);
        }

        public static Guid CreateVersion5(Guid namespaceId, byte[] name)
        {
            var input = new byte[16 + name.Length];
            namespaceId.TryWriteBytes(input.AsSpan(0, 16), bigEndian: true, out _);
            name.CopyTo(input, 16);

            var hash = SHA1.HashData(input);
            hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }
    }
}
