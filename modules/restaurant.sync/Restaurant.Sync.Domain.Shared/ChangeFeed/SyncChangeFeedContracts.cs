using System;
using System.Linq;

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
/// Feed satırında CLR tip adı taşınmaz. Bu kapalı liste payload güvenliğini sağlar; kutu listede
/// olmayan (daha yeni buluttan gelen) bir türü reddetmez, atlar ve sayar (<see cref="IsKnown"/>).
/// </summary>
public static class SyncChangeFeedProjectionKinds
{
    private static readonly System.Collections.Generic.HashSet<string> Known = typeof(SyncChangeFeedProjectionKinds)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(field => field.IsLiteral && field.FieldType == typeof(string))
        .Select(field => (string)field.GetRawConstantValue()!)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>Kutunun bu sürümünün tanıdığı bir projection türü mü.</summary>
    public static bool IsKnown(string? kind) => kind != null && Known.Contains(kind);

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
