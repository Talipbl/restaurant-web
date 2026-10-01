using System;

namespace Restaurant.Shared.Authority;

/// <summary>
/// Async akışa bağlı yazma otoritesi. Değer yoksa güvenli varsayılan buluttur.
/// </summary>
public interface IWriteAuthorityContext
{
    WriteAuthority Current { get; }

    IDisposable Change(WriteAuthority authority);
}
