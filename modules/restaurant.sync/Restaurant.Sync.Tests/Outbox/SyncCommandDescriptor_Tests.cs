using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Outbox;
using Shouldly;
using Volo.Abp.DynamicProxy;
using Xunit;

namespace Restaurant.Sync.Tests.Outbox;

public class SyncCommandDescriptor_Tests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Olusturma_komutu_sahiplik_surumu_0_beklemeli()
    {
        var payload = Describe(new SyncCommandAttribute("OpenBusinessDay", "BusinessDay") { AggregateIdFromResult = true });

        payload.ExpectedOwnershipVersion.ShouldBe(0);
    }

    [Fact]
    public void Kimligi_sonuctan_alan_ama_olusturmayan_komut_guncel_surumu_beklemeli()
    {
        // 24.09 sahası: CloseBusinessDay "oluşturma" sayılıp 0 gönderiyordu, bulut
        // Shared:Ownership:VersionMismatch ile reddedip şubenin kuyruğunu kilitliyordu.
        var payload = Describe(new SyncCommandAttribute("CloseBusinessDay", "BusinessDay")
        {
            AggregateIdFromResult = true,
            CreatesAggregate = false
        });

        payload.ExpectedOwnershipVersion.ShouldBe(1);
    }

    [Fact]
    public void Gun_kapanisi_olusturma_komutu_olarak_isaretlenmemeli()
    {
        var attribute = typeof(BusinessDayAppService).GetMethod(nameof(BusinessDayAppService.CloseAsync))!
            .GetCustomAttribute<SyncCommandAttribute>()!;

        attribute.AggregateIdFromResult.ShouldBeTrue();
        attribute.CreatesAggregate.ShouldBeFalse();
    }

    private static SyncInvocationPayload Describe(SyncCommandAttribute attribute)
    {
        var invocation = new FakeInvocation(new { Id = Guid.NewGuid() });
        var description = new SyncCommandDescriptor().Describe(invocation, attribute, previousCommittedSeq: 0);
        return JsonSerializer.Deserialize<SyncInvocationPayload>(description.PayloadJson, JsonOptions)!;
    }

    private sealed class FakeInvocation(object returnValue) : IAbpMethodInvocation
    {
        public object[] Arguments { get; } = [];
        public IReadOnlyDictionary<string, object> ArgumentsDictionary { get; } = new Dictionary<string, object>();
        public Type[] GenericArguments { get; } = [];
        public object TargetObject => this;
        public MethodInfo Method { get; } = typeof(FakeInvocation).GetMethod(nameof(ProceedAsync))!;
        public object ReturnValue { get; set; } = returnValue;
        public Task ProceedAsync() => Task.CompletedTask;
    }
}
