using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;

namespace Restaurant.Sync.Tests.Events;

public enum SyncEventTestStatus
{
    Open = 0,
    Closed = 1,
    Cancelled = 2
}

/// <summary>Olay tipi olarak yalnız testte kullanılan aggregate: işaretli ve işaretsiz alanlar, owned koleksiyon.</summary>
public class SyncEventTestRoot
{
    public Guid Id { get; private set; }

    /// <summary>İşaretli, boş olamaz.</summary>
    public decimal Price { get; private set; }

    /// <summary>İşaretli enum; migration snapshot'ı enum değerini yazamadığı için ayrıca sınanır.</summary>
    public SyncEventTestStatus Status { get; private set; }

    /// <summary>İşaretli ve boş olabilir: gövdede <c>null</c> olarak gelen değere varsayılan yazılmaz.</summary>
    public decimal? Discount { get; private set; }

    /// <summary>İşaretsiz, boş olabilir.</summary>
    public string? Note { get; private set; }

    /// <summary>İşaretsiz, boş olamaz.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Yalnız <see cref="SyncEventTestVariant.ExtraField"/> modelinde vardır.</summary>
    public string? Extra { get; private set; }

    public List<SyncEventTestItem> Items { get; private set; } = new();
}

[Owned]
public class SyncEventTestItem
{
    public int Position { get; private set; }

    /// <summary>İşaretli.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>İşaretsiz, boş olamaz.</summary>
    public string Label { get; private set; } = string.Empty;

    /// <summary>İşaretsiz, boş olabilir.</summary>
    public string? Remark { get; private set; }
}

/// <summary>Aynı test aggregate'inin şema testlerinde değiştirilmiş şekilleri.</summary>
public enum SyncEventTestVariant
{
    Marked = 0,

    /// <summary>Hiçbir alan işaretli değil; migration farkı karşılaştırması için.</summary>
    Unmarked = 1,

    /// <summary>Köke yeni bir alan eklenmiş.</summary>
    ExtraField = 2,

    /// <summary>Owned çocuktaki <c>Weight</c> alanının tipi <c>int?</c> (varsayılan şekilde <c>decimal?</c>).</summary>
    ItemWeightAsInt = 3
}

/// <summary>
/// Üretimdeki context tabanının yaptığı gibi varsayılan kuralını kaydeden, yalnız test modelini
/// kuran context. Aynı CLR tipinden farklı şekiller üretebilmek için model önbelleği anahtarı
/// şekli de içerir.
/// </summary>
public class SyncEventTestDbContext(DbContextOptions<SyncEventTestDbContext> options, SyncEventTestVariant variant)
    : DbContext(options)
{
    public SyncEventTestVariant Variant { get; } = variant;

    public static SyncEventTestDbContext Create(SyncEventTestVariant variant = SyncEventTestVariant.Marked)
    {
        var options = new DbContextOptionsBuilder<SyncEventTestDbContext>()
            .UseSqlite("Data Source=:memory:")
            .ReplaceService<IModelCacheKeyFactory, VariantModelCacheKeyFactory>()
            .Options;

        return new SyncEventTestDbContext(options, variant);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.Conventions.Add(_ => new SyncDefaultConvention());
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var marked = Variant != SyncEventTestVariant.Unmarked;

        modelBuilder.Entity<SyncEventTestRoot>(root =>
        {
            root.ToTable("SyncEventTestRoots");
            root.HasKey(x => x.Id);
            root.Property(x => x.Id).ValueGeneratedNever();

            var price = root.Property(x => x.Price).HasPrecision(18, 4);
            var status = root.Property(x => x.Status).HasConversion<int>();
            var discount = root.Property(x => x.Discount).HasPrecision(18, 4);

            if (marked)
            {
                price.HasSyncDefault(7.5m);
                status.HasSyncDefault(SyncEventTestStatus.Closed);
                discount.HasSyncDefault(5m);
            }

            root.Property(x => x.Code).IsRequired();

            if (Variant != SyncEventTestVariant.ExtraField)
            {
                root.Ignore(x => x.Extra);
            }

            root.OwnsMany(x => x.Items, item =>
            {
                item.ToTable("SyncEventTestItems");
                item.WithOwner().HasForeignKey("RootId");
                item.HasKey("RootId", nameof(SyncEventTestItem.Position));
                item.Property(x => x.Position).ValueGeneratedNever();
                item.Property(x => x.Label).IsRequired();

                var quantity = item.Property(x => x.Quantity).HasPrecision(18, 4);

                if (marked)
                {
                    quantity.HasSyncDefault(1m);
                }

                // CLR'de karşılığı olmayan, şekil testinde tipi değiştirilen alan.
                if (Variant == SyncEventTestVariant.ItemWeightAsInt)
                {
                    item.Property<int?>("Weight");
                }
                else
                {
                    item.Property<decimal?>("Weight").HasPrecision(18, 4);
                }
            });
        });
    }

    private sealed class VariantModelCacheKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime)
            => (context.GetType(), ((SyncEventTestDbContext)context).Variant, designTime);
    }
}

/// <summary>Olay testlerinin ortak yardımcıları: test olay tipinin seçenekleri, tam gövde ve olay üretimi.</summary>
public static class SyncEventTestKit
{
    public const string EventType = "TestRoot";

    public static JsonElement Json(object? value)
        => JsonSerializer.SerializeToElement(value, BootstrapJson.Options);

    public static SyncEventOptions Options(int currentVersion = 1)
    {
        var options = new SyncEventOptions();
        options.AddEventType<SyncEventTestRoot>(EventType, currentVersion);

        return options;
    }

    public static SyncEventReader Reader(SyncEventOptions? options = null)
    {
        var wrapped = Microsoft.Extensions.Options.Options.Create(options ?? Options());

        return new SyncEventReader(wrapped, Chain(wrapped));
    }

    public static SyncEventUpcasterChain Chain(
        Microsoft.Extensions.Options.IOptions<SyncEventOptions> options,
        Microsoft.Extensions.Logging.ILogger<SyncEventUpcasterChain>? logger = null)
        => new(options, logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncEventUpcasterChain>.Instance);

    /// <summary>Test modelinin bütün alanlarını, varsayılanlardan farklı değerlerle taşıyan gövde.</summary>
    public static BootstrapRow FullBody()
    {
        var body = new BootstrapRow();
        body.Values["Id"] = Json(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        body.Values["Price"] = Json(12.25m);
        body.Values["Status"] = Json(2);
        body.Values["Discount"] = Json(1.5m);
        body.Values["Note"] = Json("not");
        body.Values["Code"] = Json("C-1");

        body.Owned["Items"] =
        [
            Item(0, 3m, "ilk", "r0"),
            Item(1, 4m, "ikinci", null)
        ];

        return body;
    }

    public static BootstrapRow Item(int position, decimal quantity, string label, string? remark)
    {
        var item = new BootstrapRow();
        item.Values["Position"] = Json(position);
        item.Values["Quantity"] = Json(quantity);
        item.Values["Label"] = Json(label);
        item.Values["Remark"] = Json(remark);
        item.Values["Weight"] = Json(null);

        return item;
    }

    /// <summary>Özeti gövdeden hesaplanmış, geçerli bir olay; <paramref name="tweak"/> özetten sonra çalışır.</summary>
    public static SyncEvent Event(
        BootstrapRow body,
        int version = 1,
        string eventType = EventType,
        Action<SyncEventEnvelope>? tweak = null)
    {
        var envelope = new SyncEventEnvelope
        {
            EventId = Guid.NewGuid(),
            StreamId = eventType + "/" + body.Values["Id"].GetGuid(),
            StreamSeq = 1,
            EventType = eventType,
            SchemaVersion = version,
            OccurredAt = new DateTime(2026, 10, 9, 10, 0, 0, DateTimeKind.Utc),
            BoxId = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            OrganizationUnitId = Guid.NewGuid(),
            PayloadHash = SyncEventPayloadHasher.Compute(body)
        };

        tweak?.Invoke(envelope);

        return new SyncEvent { Envelope = envelope, Body = body };
    }

    public static IModel Model()
    {
        using var context = SyncEventTestDbContext.Create();

        return context.Model;
    }
}
