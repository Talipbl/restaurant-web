using System;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Authority;

public sealed class WriteAuthorityContext : IWriteAuthorityContext, ISingletonDependency
{
    private static readonly AsyncLocal<WriteAuthority?> CurrentAuthority = new();

    public WriteAuthority Current => CurrentAuthority.Value ?? WriteAuthority.Cloud;

    public IDisposable Change(WriteAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(authority);

        var previous = CurrentAuthority.Value;
        CurrentAuthority.Value = authority;
        return new RestoreScope(previous);
    }

    private sealed class RestoreScope(WriteAuthority? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            CurrentAuthority.Value = previous;
            _disposed = true;
        }
    }
}
