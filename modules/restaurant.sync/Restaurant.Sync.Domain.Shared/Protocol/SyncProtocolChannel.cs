namespace Restaurant.Sync.Protocol;

/// <summary>
/// Bulutun kutunun protokol sürümünü aralıkla kontrol ettiği aşağı kanalların adları.
/// Her kanalın sürümü ayrıdır: bir kanalın taşıma biçimi değişince diğerleri etkilenmez.
/// </summary>
public static class SyncProtocolChannel
{
    public const string Definition = "Definition";
    public const string Configuration = "Configuration";
    public const string BranchCommand = "BranchCommand";
}
