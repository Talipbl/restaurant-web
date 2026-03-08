using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Recipes
{
    public static class RecipeDbProperties
    {
        public static string DbTablePrefix { get; set; } = "Recipe_";

        public static string? DbSchema { get; set; } = null;

        public const string ConnectionStringName = "Default";
    }
}
