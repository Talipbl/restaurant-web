using System;

namespace Restaurant.Sync.ChangeFeed;

/// <summary>BranchBox'a doğru akan kalıcı değişiklik kanalları.</summary>
public enum SyncChangeFeedChannel
{
    Catalog = 1,
    Identity = 2
}

/// <summary>Projection'ın yeniden okunacağını veya yerelden kaldırılacağını belirten sinyal.</summary>
public enum SyncChangeFeedOperation
{
    Upsert = 1,
    Delete = 2,
    ResetRequired = 3
}

/// <summary>
/// Feed satırında CLR tip adı taşınmaz. Bu kapalı liste hem payload güvenliğini hem de eski
/// kutuların yeni bir projection türünü açıkça reddetmesini sağlar.
/// </summary>
public static class SyncChangeFeedProjectionKinds
{
    public const string Baseline = "baseline";
    public const string Category = "category";
    public const string Department = "department";
    public const string Table = "table";
    public const string ModifierGroup = "modifier-group";
    public const string ModifierOption = "modifier-option";
    public const string Product = "product";
    public const string ProductVariant = "product-variant";
    public const string Menu = "menu";
    public const string Campaign = "campaign";
    public const string User = "user";
    public const string Role = "role";
    public const string Permission = "permission";
    public const string OrganizationUnit = "organization-unit";
    public const string Pin = "pin";
}

public static class SyncChangeFeedConsts
{
    public const int MaxProjectionKindLength = 64;
    public const int MaxLeaseOwnerLength = 96;
    public static readonly Guid InitialGeneration = Guid.Parse("5f129df7-a3dd-4aa4-80a4-8a567e66db5f");
}
