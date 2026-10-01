using System;

namespace Restaurant.Sync.BranchCommands;

public enum BranchCommandStatus
{
    Queued = 0,
    Delivered = 1,
    Executing = 2,
    AwaitingReplay = 3,
    Completed = 4,
    RetryScheduled = 5,
    Rejected = 6,
    Cancelled = 7,
    Expired = 8,
    ManualIntervention = 9
}

public enum BranchCommandOutcome
{
    Executing = 1,
    AwaitingReplay = 2,
    Completed = 3,
    RetryableFailure = 4,
    Rejected = 5,
    ManualIntervention = 6
}

public static class BranchCommandConsts
{
    public const int ProtocolVersion = 1;
    public const int MaxCommandNameLength = 128;
    public const int MaxIdempotencyKeyLength = 128;
    public const int MaxHashLength = 64;
    public const int MaxErrorCodeLength = 256;
    public const int MaxErrorSummaryLength = 1024;
    public const int MaxPayloadLength = 1_000_000;
}

