using System;

namespace Restaurant.Sync.Tests;

/// <summary>
/// bkz. REST-296 - kutu tarafı testlerinin paylaştığı şube kimliği.
///
/// Kutunun şubesi yapılandırmadan gelir ve çalışırken değişmez; testin kurduğu veri de aynı
/// şubede olmak zorundadır, yoksa servis onu hiç görmez.
/// </summary>
public static class SyncTestData
{
    public static readonly Guid BranchId = Guid.Parse("44444444-4444-4444-4444-444444444444");
}
