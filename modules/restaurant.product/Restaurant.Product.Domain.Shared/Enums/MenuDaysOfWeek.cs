using System;

namespace Restaurant.Products.Enums
{
    /// <summary>
    /// bkz. REST-184 - bir Menu'nün hangi haftanın günlerinde geçerli olduğu. System.DayOfWeek'ten
    /// BAĞIMSIZ (Product modülüne özel [Flags] bitmask) - SalesChannel'ın aksine cross-module
    /// PAYLAŞILMIYOR, yalnızca Menu kullanıyor.
    /// </summary>
    [Flags]
    public enum MenuDaysOfWeek
    {
        None = 0,
        Monday = 1,
        Tuesday = 2,
        Wednesday = 4,
        Thursday = 8,
        Friday = 16,
        Saturday = 32,
        Sunday = 64,
        All = Monday | Tuesday | Wednesday | Thursday | Friday | Saturday | Sunday
    }
}
