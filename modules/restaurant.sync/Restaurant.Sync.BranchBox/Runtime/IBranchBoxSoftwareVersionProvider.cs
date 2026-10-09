namespace Restaurant.Sync.Runtime;

/// <summary>
/// Kutunun çalıştırdığı yazılım sürümü. Sürüm değişince her aşağı kanal bir kez tam eşitleme
/// yapar: önceki sürümün tanımayıp atladığı veri yalnız tam veriyle gelir.
/// </summary>
public interface IBranchBoxSoftwareVersionProvider
{
    string Version { get; }
}
