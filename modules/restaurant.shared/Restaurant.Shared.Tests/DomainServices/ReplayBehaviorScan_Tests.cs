using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Shouldly;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;
using Volo.Abp.EventBus.Local;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// Yerel olay işleyicileri bulutta yansıtma ve başlangıç paketi sırasında sınıflandırmalarına göre davranır:
/// "dış etkiyi bastır" işaretli işleyici çalışmaz, "koru" işaretli işleyici çalışır. Sınıflanmamış
/// işleyici adıyla yakalanır.
/// </summary>
public class ReplayBehaviorScan_Tests : SharedIntegrationTestBase
{
    /* Spec 0009 AC-50 */

    [Fact]
    public async Task During_projection_a_suppressing_handler_should_not_run_and_a_preserving_one_should()
    {
        var bus = GetRequiredService<ILocalEventBus>();
        ProjectionProbeHandlers.Reset();

        using (SyncProjectionScope.Begin())
        {
            await bus.PublishAsync(new ProjectionProbeEto(), onUnitOfWorkComplete: false);
        }

        ProjectionProbeHandlers.SuppressedCalls.ShouldBe(0);
        ProjectionProbeHandlers.PreservedCalls.ShouldBe(1);

        await bus.PublishAsync(new ProjectionProbeEto(), onUnitOfWorkComplete: false);

        ProjectionProbeHandlers.SuppressedCalls.ShouldBe(1);
        ProjectionProbeHandlers.PreservedCalls.ShouldBe(2);
    }

    [Fact]
    public async Task Should_Not_Run_Suppressing_Handler_During_Bootstrap_Import()
    {
        var bus = GetRequiredService<ILocalEventBus>();
        ProjectionProbeHandlers.Reset();

        using (BootstrapImportScope.Begin())
        {
            await bus.PublishAsync(new ProjectionProbeEto(), onUnitOfWorkComplete: false);
        }

        ProjectionProbeHandlers.SuppressedCalls.ShouldBe(0);
        ProjectionProbeHandlers.PreservedCalls.ShouldBe(1);
    }

    /* Spec 0009 AC-51 */

    [Fact]
    public void An_unclassified_handler_should_be_reported_by_name()
    {
        ReplayBehaviorClassification.IsRestaurantLocalEventHandler(typeof(UnclassifiedProbeHandler)).ShouldBeTrue();

        var exception = Should.Throw<InvalidOperationException>(
            () => ReplayBehaviorClassification.EnsureClassified(typeof(UnclassifiedProbeHandler)));

        exception.Message.ShouldContain(nameof(UnclassifiedProbeHandler));
    }

    /* Spec 0009 AC-51: tarama — yüklü uygulama derlemelerindeki her yerel olay işleyicisi sınıflıdır. */

    [Fact]
    public void Every_loaded_application_event_handler_should_be_classified()
    {
        var unclassified = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("Restaurant.", StringComparison.Ordinal) == true)
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && t != typeof(UnclassifiedProbeHandler))
            .Where(ReplayBehaviorClassification.IsRestaurantLocalEventHandler)
            .Where(t => !Attribute.IsDefined(t, typeof(ReplayBehaviorAttribute)))
            .Select(t => t.FullName)
            .ToList();

        unclassified.ShouldBeEmpty();
    }
}

public class ProjectionProbeEto
{
}

public static class ProjectionProbeHandlers
{
    private static int _suppressed;
    private static int _preserved;

    public static int SuppressedCalls => _suppressed;

    public static int PreservedCalls => _preserved;

    public static void Reset()
    {
        _suppressed = 0;
        _preserved = 0;
    }

    public static void Suppressed() => Interlocked.Increment(ref _suppressed);

    public static void Preserved() => Interlocked.Increment(ref _preserved);
}

[ReplayBehavior(ReplayBehavior.SuppressExternalEffect)]
public class SuppressingProbeHandler : ILocalEventHandler<ProjectionProbeEto>, ITransientDependency
{
    public virtual Task HandleEventAsync(ProjectionProbeEto eventData)
    {
        ProjectionProbeHandlers.Suppressed();
        return Task.CompletedTask;
    }
}

[ReplayBehavior(ReplayBehavior.Preserve)]
public class PreservingProbeHandler : ILocalEventHandler<ProjectionProbeEto>, ITransientDependency
{
    public virtual Task HandleEventAsync(ProjectionProbeEto eventData)
    {
        ProjectionProbeHandlers.Preserved();
        return Task.CompletedTask;
    }
}

/// <summary>Sınıflanmamış işleyici örneği; kaydedilmez, yalnız tarama kuralının mesajını sınar.</summary>
[DisableConventionalRegistration]
public class UnclassifiedProbeHandler : ILocalEventHandler<ProjectionProbeEto>
{
    public Task HandleEventAsync(ProjectionProbeEto eventData) => Task.CompletedTask;
}
