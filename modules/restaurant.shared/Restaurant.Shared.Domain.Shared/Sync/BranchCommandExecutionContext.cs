using System;
using System.Threading;

namespace Restaurant.Shared.Sync;

/// <summary>Buluttan gelen komutun kutudaki domain işlemi boyunca taşıdığı korelasyon bağlamı.</summary>
public static class BranchCommandExecutionContext
{
    private static readonly AsyncLocal<State?> CurrentState = new();
    public static State? Current => CurrentState.Value;

    public static IDisposable Change(Guid commandId, Guid? aggregateId, DateTime occurredAt)
    {
        var previous = CurrentState.Value;
        CurrentState.Value = new State(commandId, aggregateId, occurredAt);
        return new Restore(previous);
    }

    public sealed record State(Guid CommandId, Guid? AggregateId, DateTime OccurredAt);
    private sealed class Restore(State? previous) : IDisposable
    {
        public void Dispose() => CurrentState.Value = previous;
    }
}
