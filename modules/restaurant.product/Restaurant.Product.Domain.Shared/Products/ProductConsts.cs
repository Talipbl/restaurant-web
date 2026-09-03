using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Products.Constants
{
    public static class ProductConsts
    {
        public const int MaxNameLength = 200;
        public const int MaxCodeLength = 50;
        public const int MaxDescriptionLength = 2000;
        public const int MaxUnitLength = 20;
    }

    public static class ProductCategoryConsts
    {
        public const int MaxNameLength = 100;
        public const int MaxCodeLength = 50;
        public const int MaxDescriptionLength = 500;
    }

    public static class ModifierGroupConsts
    {
        public const int MaxNameLength = 100;
        public const int MaxCodeLength = 50;
    }

    public static class ModifierOptionConsts
    {
        public const int MaxNameLength = 100;
    }

    public static class MenuConsts
    {
        public const int MaxNameLength = 100;
        public const int MaxCodeLength = 50;
    }

    public static class CampaignConsts
    {
        public const int MaxNameLength = 100;
        public const int MaxCodeLength = 50;
    }

    /// <summary>bkz. REST-218 - gelir merkezi (bar/mutfak/vb).</summary>
    public static class DepartmentConsts
    {
        public const int MaxNameLength = 100;
    }

    /// <summary>bkz. REST-282 - ürün varyantı barkodları.</summary>
    public static class ProductBarcodeConsts
    {
        /// <summary>GTIN-14 en uzun standart barkoddur; kalan pay iç/serbest barkodlar içindir.</summary>
        public const int MaxValueLength = 50;
    }
}
