using System;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// bkz. REST-294 - <see cref="ICurrentTerminal"/>'in AsyncLocal uygulaması.
    ///
    /// Singleton + AsyncLocal, <see cref="CurrentOrganizationUnit"/> ile aynı gerekçeye dayanır:
    /// scoped bir kayıt, değeri ilk isteğe kilitler ve sonraki isteklere sızdırır. Terminal
    /// bilgisi sipariş NUMARASINA girdiği için sızıntı burada yanlış numaralanmış sipariş demek.
    /// </summary>
    public class CurrentTerminal : ICurrentTerminal, ISingletonDependency
    {
        private static readonly AsyncLocal<TerminalScope?> Current = new();

        public Guid? Id => Current.Value?.Id;

        public string? Code => Current.Value?.Code;

        public IDisposable Change(Guid? terminalId, string? terminalCode)
        {
            var previous = Current.Value;
            Current.Value = terminalId.HasValue
                ? new TerminalScope(terminalId.Value, terminalCode)
                : null;

            return new RestoreScope(previous);
        }

        private sealed record TerminalScope(Guid Id, string? Code);

        private sealed class RestoreScope(TerminalScope? previous) : IDisposable
        {
            private bool _disposed;

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                Current.Value = previous;
                _disposed = true;
            }
        }
    }
}
