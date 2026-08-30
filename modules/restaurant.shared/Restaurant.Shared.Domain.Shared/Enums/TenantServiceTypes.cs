using System;

namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-271 - işletmenin sunduğu hizmet tipleri. Bir işletme birden fazlasını
    /// sunabildiği için bayrak (flags) enum'dur.
    /// </summary>
    [Flags]
    public enum TenantServiceTypes
    {
        None = 0,

        /// <summary>Masada servis.</summary>
        DineIn = 1,

        /// <summary>Paket servis (kurye ile teslim).</summary>
        Delivery = 2,

        /// <summary>Gel-al.</summary>
        Takeaway = 4
    }
}
