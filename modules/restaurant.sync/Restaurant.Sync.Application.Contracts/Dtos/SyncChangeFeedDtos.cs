using System;
using System.Collections.Generic;
using Restaurant.Sync.ChangeFeed;

namespace Restaurant.Sync.Dtos;

/// <summary>Payload taşımayan, kutu inbox'ında tekilleştirilen feed zarfı.</summary>
public class SyncChangeFeedEnvelopeDto
{
    public Guid Id { get; set; }
    public long Sequence { get; set; }
    public string ProjectionKind { get; set; } = string.Empty;
    public Guid ProjectionId { get; set; }
    public SyncChangeFeedOperation Operation { get; set; }
    public DateTime OccurredAt { get; set; }
}

public interface ISyncChangeFeedRequest
{
    Guid? FeedGeneration { get; }
    long? AfterSequence { get; }
}

public interface ISyncChangeFeedResponse
{
    bool UsesChangeFeed { get; set; }
    Guid? FeedGeneration { get; set; }
    long? FromSequence { get; set; }
    long? ToSequence { get; set; }
    long? MinAvailableSequence { get; set; }
    bool ResetRequired { get; set; }
    List<SyncChangeFeedEnvelopeDto> Changes { get; set; }
}
