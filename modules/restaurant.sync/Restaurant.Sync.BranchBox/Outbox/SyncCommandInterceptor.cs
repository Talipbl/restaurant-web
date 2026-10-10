using System;
using System.Reflection;
using System.Threading.Tasks;
using Restaurant.Shared.Sync;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Outbox;

public class SyncCommandInterceptor : AbpInterceptor, ITransientDependency
{
    private const string LegacyCommandItemKey = "Restaurant.Sync.LegacyCommand";

    private readonly ISyncCommandRecorder _recorder;
    private readonly IBranchBoxClock _clock;
    private readonly IClock _abpClock;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public SyncCommandInterceptor(
        ISyncCommandRecorder recorder,
        IBranchBoxClock clock,
        IClock abpClock,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _recorder = recorder;
        _clock = clock;
        _abpClock = abpClock;
        _unitOfWorkManager = unitOfWorkManager;
    }

    /// <summary>
    /// İş biriminde eski yoldan giden bir komut çalıştı mı. Bu komutun yazdığı stok hareketi bulutta
    /// komutun yeniden çalıştırılmasıyla oluşur; olay olarak da gönderilirse bulutta iki kez yazılır.
    /// <para>
    /// İşaret iş biriminde durur, çünkü kayıt iş birimi tamamlanırken, komut metodu döndükten sonra
    /// yapılır. İşaret iş biriminin sonuna kadar kalır: aynı iş biriminde komuttan sonra yapılan başka
    /// bir işlemin stok hareketi de olay olarak yakalanmaz.
    /// </para>
    /// </summary>
    public static bool IsLegacyCommand(IUnitOfWork? unitOfWork) =>
        unitOfWork != null && unitOfWork.Items.ContainsKey(LegacyCommandItemKey);

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        if (ReplayContext.Operation != null)
        {
            await invocation.ProceedAsync();
            return;
        }

        var attribute = invocation.Method.GetCustomAttribute<SyncCommandAttribute>(inherit: true);
        if (attribute == null)
        {
            if (invocation.Method.GetCustomAttribute<BranchOperationAttribute>(inherit: true) == null)
            {
                await invocation.ProceedAsync();
                return;
            }

            // Komut yazmayan şube işlemi yalnız kutu saatini alır; sonucu buluta olay olarak gider.
            using (OperationTime.Capture(ToOperationTime(_clock.Now)))
            {
                await invocation.ProceedAsync();
            }

            return;
        }

        if (_unitOfWorkManager.Current != null)
        {
            _unitOfWorkManager.Current.Items[LegacyCommandItemKey] = true;
        }

        using var time = OperationTime.Capture(ToOperationTime(_clock.Now));
        using var attachments = ReplayContext.CaptureAttachments();
        await invocation.ProceedAsync();
        await _recorder.RecordAsync(invocation, attribute);
    }

    /// <summary>
    /// Kutu saati (monoton, bulutla hizalı) UTC üretir; domain ve bulut ise ABP <see cref="IClock"/>
    /// türünde (yapılandırmada yerel) çalışır. Yakalanan zaman <c>OpenedAt</c>, <c>OccurredAt</c> ve
    /// oluşturma zamanı olarak yazıldığı için IClock türüne çevrilmezse kutu satırları saat dilimi
    /// kadar geride kalır, iş günü tarihi kayar ve replay sonucu bulutla eşleşmez.
    /// </summary>
    private DateTime ToOperationTime(DateTime boxNow)
        => _abpClock.Kind == DateTimeKind.Utc ? boxNow.ToUniversalTime() : boxNow.ToLocalTime();
}
