using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Shared
{
    public static class SharedDbProperties
    {
        public static string DbTablePrefix { get; set; } = "Shared_";

        public static string? DbSchema { get; set; } = null;

        public const string ConnectionStringName = "Shared";
    }
}
