using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Identity;

/// <summary>Kutu kimliğinin tek kalıcı kaynağı.</summary>
public interface IBranchBoxIdentityStore
{
    Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(BranchBoxIdentity identity, CancellationToken cancellationToken = default);

    Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default);
}

/// <summary>Kimlik dosyası okunamadığında bulut akışını güvenli biçimde durduran hata.</summary>
public sealed class BranchBoxIdentityException : Exception
{
    public BranchBoxIdentityException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
