using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Products
{
    public static class ProductDbProperties
    {
        public static string DbTablePrefix { get; set; } = "Product_";

        public static string? DbSchema { get; set; } = null;

        public const string ConnectionStringName = "Default";
    }
}
