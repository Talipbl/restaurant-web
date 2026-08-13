using System;
using System.Collections.Generic;
using System.Linq;

namespace Restaurant.Inventory
{
    /// <summary>bkz. REST-179 - AllergenType bitmask'i ile API/UI'nin kullandığı enum değer adı listesi arasında dönüşüm.</summary>
    public static class AllergenTypeConverter
    {
        public static List<string> ToNames(AllergenType tags)
        {
            return Enum.GetValues<AllergenType>()
                .Where(a => a != AllergenType.None && tags.HasFlag(a))
                .Select(a => a.ToString())
                .ToList();
        }

        public static AllergenType ToFlags(IEnumerable<string>? names)
        {
            var tags = AllergenType.None;

            if (names == null)
            {
                return tags;
            }

            foreach (var name in names)
            {
                if (Enum.TryParse<AllergenType>(name, out var parsed) && parsed != AllergenType.None)
                {
                    tags |= parsed;
                }
            }

            return tags;
        }
    }
}
