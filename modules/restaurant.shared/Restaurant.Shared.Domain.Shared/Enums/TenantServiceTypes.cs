using System;

namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// İşletmenin sunduğu hizmet tiplerini belirtir.
    /// Birden fazla değer seçilebilir.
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
