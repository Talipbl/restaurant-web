namespace Restaurant.Products.Enums
{
    /// <summary>
    /// Bir ürünün satıldığında stoktan ne düşeceğini belirler (bkz. REST-200/REST-184). Dört durum
    /// birbirini dışlar - bir ürün aynı anda birden fazla modda olamaz.
    /// </summary>
    public enum ProductStockMode
    {
        /// <summary>Üretilir; ne tükettiği reçetesinden çözülür (bkz. REST-201 - ProductConsumptionResolver). Örn. pizza, çorba.</summary>
        Recipe = 0,

        /// <summary>Bir stok kalemidir; satılınca doğrudan o kalemden düşer (reçete gerekmez). Örn. kola, su, paket cips.</summary>
        DirectStockLink = 1,

        /// <summary>Stok hareketi yoktur; bilinçli bir tercihtir. Örn. kuver, servis ücreti, garsoniye.</summary>
        None = 2,

        /// <summary>bkz. REST-184 - kombo/set menü; bileşenleri ProductComponent üzerinden ayrı ProductVariant'lardır.</summary>
        Composite = 3
    }
}
