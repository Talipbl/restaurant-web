namespace Restaurant.Products.Enums
{
    /// <summary>bkz. REST-183 - bir modifier grubundan kaç seçenek seçilebileceğini belirler.</summary>
    public enum ModifierSelectionType
    {
        /// <summary>Gruptan en fazla bir seçenek seçilebilir (ör. "Boy").</summary>
        Single = 1,

        /// <summary>Gruptan birden fazla seçenek seçilebilir (ör. "Ekstra Malzemeler").</summary>
        Multi = 2
    }
}
