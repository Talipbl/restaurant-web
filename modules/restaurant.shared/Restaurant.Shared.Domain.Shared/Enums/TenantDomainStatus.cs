namespace Restaurant.Shared.Enums
{
    /// <summary> Özel alan adı eşlemesinin doğrulama durumu. Yalnızca Verified durumundaki kayıtlar kiracı çözer.</summary>
    public enum TenantDomainStatus
    {
        Pending = 1,
        Verified = 2,
        Failed = 3,
        Disabled = 4
    }
}
