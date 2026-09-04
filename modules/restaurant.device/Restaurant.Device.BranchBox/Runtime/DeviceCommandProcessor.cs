using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Adapters;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Json;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Runtime
{
    /// <summary>
    /// bkz. REST-310 - kuyruktan TEK bir komut alıp çalıştıran ve sonuçlandıran birim.
    ///
    /// Döngüden ayrı durması bilinçlidir: testler zamanlamaya ve bir arka plan görevinin ne zaman
    /// uyanacağına bağlı kalmadan "sıradaki işi işle" diyebilmelidir. Döngü
    /// (<see cref="DeviceCommandWorker"/>) yalnızca bunu tekrar tekrar çağırır.
    ///
    /// <para>
    /// <b>Üç ayrı iş birimi kullanılır ve bu bir tercih değil zorunluluktur:</b> kiralama commit
    /// edilmeden cihaza komut gönderilirse, süreç komutun ortasında ölünce kiralama geri alınır ve
    /// iş "hiç denenmemiş" gibi görünür — cihazda çalışmış olmasına rağmen. Sıralama şudur:
    /// (1) kirala ve commit et, (2) cihaza git, (3) sonucu ayrı bir iş biriminde yaz.
    /// </para>
    /// </summary>
    public class DeviceCommandProcessor : ITransientDependency
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IJsonSerializer _jsonSerializer;
        private readonly DeviceWorkerOptions _options;

        public ILogger<DeviceCommandProcessor> Logger { get; set; }

        public DeviceCommandProcessor(
            IServiceScopeFactory scopeFactory,
            IJsonSerializer jsonSerializer,
            IOptions<DeviceWorkerOptions> options)
        {
            _scopeFactory = scopeFactory;
            _jsonSerializer = jsonSerializer;
            _options = options.Value;

            Logger = NullLogger<DeviceCommandProcessor>.Instance;
        }

        /// <summary>
        /// Sıradaki işi alır, çalıştırır ve sonuçlandırır. Alınacak iş yoksa <c>false</c> döner —
        /// döngü bu cevaba bakarak bekler.
        /// </summary>
        public async Task<bool> ProcessNextAsync(CancellationToken shutdownToken = default)
        {
            var claimed = await ClaimAsync(shutdownToken);

            if (claimed == null)
            {
                return false;
            }

            await ExecuteAndFinalizeAsync(claimed, shutdownToken);

            return true;
        }

        /// <summary>
        /// bkz. REST-310 - açılış toparlaması. Önceki kutu sürecinden kalmış kiralı işler serbest
        /// bırakılır; kiranın kendiliğinden düşmesini beklemek yeniden başlatmayı iki dakika
        /// yavaşlatırdı ve o iki dakika boyunca kasiyerin fişi çıkmazdı.
        /// </summary>
        public async Task<int> ReclaimOrphanedAsync()
        {
            return await InScopeAsync(async provider =>
            {
                var queue = provider.GetRequiredService<DeviceCommandQueue>();

                return await queue.ReclaimOrphanedAsync(_options.LeaseOwnerPrefix, _options.LeaseOwner);
            });
        }

        /* ========================================
         * 1) KİRALAMA
         * ======================================== */

        private async Task<ClaimedCommand?> ClaimAsync(CancellationToken shutdownToken)
        {
            if (shutdownToken.IsCancellationRequested)
            {
                return null;
            }

            return await InScopeAsync(async provider =>
            {
                var queue = provider.GetRequiredService<DeviceCommandQueue>();

                var command = await queue.ClaimNextAsync(_options.LeaseOwner, _options.LeaseDuration);

                if (command == null)
                {
                    return null;
                }

                return new ClaimedCommand(
                    command.Id, command.DeviceId, command.CommandType, command.IdempotencyKey, command.Payload);
            });
        }

        /* ========================================
         * 2) ÇALIŞTIRMA + 3) SONUÇLANDIRMA
         * ======================================== */

        private async Task ExecuteAndFinalizeAsync(ClaimedCommand command, CancellationToken shutdownToken)
        {
            using var timeoutSource = new CancellationTokenSource(_options.CommandTimeout);
            using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
                timeoutSource.Token, shutdownToken);

            // Kira, komut çalışırken arka planda yenilenir. Yenilenmezse uzun süren bir komut
            // (ÖKC onayı bekleyen ödeme) hâlâ çalışırken başka bir çalışana açılır.
            using var renewalSource = new CancellationTokenSource();
            var renewalTask = RenewLeaseLoopAsync(command.Id, renewalSource.Token);

            DeviceCommandResult result;

            try
            {
                result = await ExecuteAsync(command, linkedSource.Token);
            }
            catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
            {
                // Kutu kapanıyor: iş BAŞARISIZ OLMADI, yarıda kesildi. Kirayı bırakıp çık; deneme
                // hakkı da geri verilir, yoksa beş yeniden başlatma hiç denenmemiş bir fişi
                // dead-letter'a düşürürdü.
                await StopRenewalAsync(renewalSource, renewalTask);
                await ReleaseAsync(command.Id);
                return;
            }
            catch (OperationCanceledException)
            {
                // Süre aşımı: komutun cihazda çalışıp çalışmadığı BİLİNMİYOR.
                result = DeviceCommandResult.Timeout(DateTime.UtcNow, "Komut süre aşımına uğradı.");
            }
            catch (BusinessException ex) when (IsUnroutable(ex))
            {
                // Cihaz yok ya da sürücüsü tanınmıyor: tekrar denemenin anlamı yok, komut da
                // SESSİZCE DÜŞÜRÜLMEZ - dead-letter operatöre görünen yerdir.
                await StopRenewalAsync(renewalSource, renewalTask);
                await FinalizeAsync(command, DeviceCommandDisposition.DeadLetterNow, ex.Code ?? ex.Message);
                return;
            }
            catch (Exception ex)
            {
                // Adaptör sözleşmesi "ne olduğunu dürüstçe raporla" der; istisna fırlatmak bunun
                // dışındadır ve komutun çalışıp çalışmadığını söylemez. Belirsiz sayılır.
                Logger.LogError(ex, "Cihaz komutu beklenmedik biçimde patladı: {CommandId}", command.Id);
                result = DeviceCommandResult.Unknown(DateTime.UtcNow, ex.Message);
            }

            await StopRenewalAsync(renewalSource, renewalTask);

            var disposition = DeviceCommandRetryPolicy.Decide(command.CommandType, result.Status);

            await FinalizeAsync(command, disposition, result.ErrorCode ?? result.Detail);
        }

        private async Task<DeviceCommandResult> ExecuteAsync(ClaimedCommand command, CancellationToken cancellationToken)
        {
            var adapter = await InScopeAsync(async provider =>
            {
                var resolver = provider.GetRequiredService<IDeviceAdapterResolver>();

                return await resolver.ResolveAsync(command.DeviceId, cancellationToken);
            });

            switch (command.CommandType)
            {
                case DeviceCommandType.Print:
                    {
                        var printer = RequireAdapter<IPrinterAdapter>(adapter, command);
                        var document = Deserialize<PrintDocument>(command);

                        return await printer.PrintAsync(document, cancellationToken);
                    }

                case DeviceCommandType.OpenCashDrawer:
                    {
                        var drawer = RequireAdapter<ICashDrawerAdapter>(adapter, command);

                        return await drawer.OpenAsync(cancellationToken);
                    }

                case DeviceCommandType.StartPayment:
                    {
                        var terminal = RequireAdapter<IPaymentTerminalAdapter>(adapter, command);
                        var request = Deserialize<PaymentRequest>(command);

                        // Idempotency anahtarı KUYRUĞUN anahtarıdır ve sağlayıcıya aynen taşınır.
                        // Gövdedeki değere güvenilseydi, çağıranın oradaki bir hatası kuyruğun
                        // tekilleştirmesini sağlayıcı tarafında geçersiz kılardı.
                        var withQueueKey = new PaymentRequest
                        {
                            ClientRequestId = command.IdempotencyKey,
                            Amount = request.Amount,
                            Tip = request.Tip,
                            Currency = request.Currency,
                            MethodHint = request.MethodHint
                        };

                        var payment = await terminal.StartPaymentAsync(withQueueKey, cancellationToken);

                        return ToCommandResult(payment);
                    }

                default:
                    throw new BusinessException(DevicesErrorCodes.DeviceCommandPayloadInvalid)
                        .WithData("CommandId", command.Id)
                        .WithData("CommandType", command.CommandType.ToString());
            }
        }

        private async Task FinalizeAsync(ClaimedCommand command, DeviceCommandDisposition disposition, string? detail)
        {
            await InScopeAsync(async provider =>
            {
                var queue = provider.GetRequiredService<DeviceCommandQueue>();

                switch (disposition)
                {
                    case DeviceCommandDisposition.Complete:
                        await queue.CompleteAsync(command.Id, _options.LeaseOwner);
                        break;

                    case DeviceCommandDisposition.Retry:
                        await queue.FailAsync(command.Id, _options.LeaseOwner, Trim(detail));
                        break;

                    // Deneme hakkını beklemeden dead-letter'a düşürmenin yolu, hak sınırını 1
                    // vermektir: kiralama sırasında sayaç zaten artmıştır.
                    case DeviceCommandDisposition.DeadLetterNow:
                        await queue.FailAsync(command.Id, _options.LeaseOwner, Trim(detail), maxAttempts: 1);
                        break;

                    case DeviceCommandDisposition.MarkUnknown:
                        await queue.MarkUnknownAsync(command.Id, _options.LeaseOwner, Trim(detail));
                        break;
                }

                return true;
            });
        }

        private async Task ReleaseAsync(Guid commandId)
        {
            await InScopeAsync(async provider =>
            {
                var queue = provider.GetRequiredService<DeviceCommandQueue>();

                await queue.ReleaseAsync(commandId, _options.LeaseOwner);

                return true;
            });
        }

        /* ========================================
         * KİRA YENİLEME
         * ======================================== */

        private async Task RenewLeaseLoopAsync(Guid commandId, CancellationToken cancellationToken)
        {
            // Kiranın yarısında bir yenilenir: bir yenilemenin kaçırılması işi hemen sahipsiz
            // bırakmaz, ama iki kaçırma bırakır - bu da sorunun sessiz kalmamasını sağlar.
            var interval = TimeSpan.FromTicks(_options.LeaseDuration.Ticks / 2);

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(interval, cancellationToken);

                    await InScopeAsync(async provider =>
                    {
                        var queue = provider.GetRequiredService<DeviceCommandQueue>();

                        await queue.RenewLeaseAsync(commandId, _options.LeaseOwner, _options.LeaseDuration);

                        return true;
                    });
                }
            }
            catch (OperationCanceledException)
            {
                // Komut bitti; yenilemenin durması beklenen davranış.
            }
            catch (Exception ex)
            {
                // Yenileme patlarsa komut yine de çalışmaya devam eder; kira düşerse iş yeniden
                // alınabilir hâle gelir. Sessiz kalmaması önemli.
                Logger.LogWarning(ex, "Kira yenilenemedi: {CommandId}", commandId);
            }
        }

        private static async Task StopRenewalAsync(CancellationTokenSource source, Task renewalTask)
        {
            source.Cancel();

            try
            {
                await renewalTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        /* ========================================
         * YARDIMCILAR
         * ======================================== */

        /// <summary>
        /// Her iş birimi kendi kapsamında ve kendi kiracı/şube bağlamında koşar. Worker bir HTTP
        /// isteğinin içinde olmadığı için bu bağlamı kuran başka kimse yoktur
        /// (<c>SiteScopeMiddleware</c> yalnızca istekleri kapsar).
        /// </summary>
        private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            using var scope = _scopeFactory.CreateScope();
            var provider = scope.ServiceProvider;

            var currentTenant = provider.GetRequiredService<ICurrentTenant>();
            var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
            var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

            using (currentTenant.Change(_options.TenantId))
            {
                currentOu.Change(_options.OrganizationUnitId);

                using var uow = uowManager.Begin(requiresNew: true);

                var result = await action(provider);

                await uow.CompleteAsync();

                return result;
            }
        }

        private TAdapter RequireAdapter<TAdapter>(IDeviceAdapter adapter, ClaimedCommand command)
            where TAdapter : class, IDeviceAdapter
        {
            if (adapter is TAdapter typed)
            {
                return typed;
            }

            // Cihaz kaydı ile komut türü uyuşmuyor (yazıcıya "ödeme başlat" denmiş). Tekrar denemek
            // düzeltmez; yapılandırma hatasıdır ve operatöre görünmelidir.
            throw new BusinessException(DevicesErrorCodes.DeviceAdapterNotFound)
                .WithData("CommandId", command.Id)
                .WithData("DriverKey", adapter.DriverKey)
                .WithData("Kind", adapter.Kind.ToString());
        }

        private T Deserialize<T>(ClaimedCommand command)
        {
            try
            {
                var value = _jsonSerializer.Deserialize<T>(command.Payload);

                if (value == null)
                {
                    throw new BusinessException(DevicesErrorCodes.DeviceCommandPayloadInvalid);
                }

                return value;
            }
            catch (Exception ex) when (ex is not BusinessException)
            {
                throw new BusinessException(DevicesErrorCodes.DeviceCommandPayloadInvalid, innerException: ex)
                    .WithData("CommandId", command.Id)
                    .WithData("CommandType", command.CommandType.ToString());
            }
        }

        /// <summary>
        /// Ödeme sonucunun cihaz sonucuna çevrilmesi. <c>Declined</c> ve <c>Cancelled</c> KESİN
        /// sonuçlardır; kuyruk açısından "başarısız"tırlar ama tekrar denenmezler (bkz.
        /// <see cref="DeviceCommandRetryPolicy"/>) - reddedilen kartı beş kez denemek anlamsızdır,
        /// karar kasiyerindir.
        /// </summary>
        private static DeviceCommandResult ToCommandResult(PaymentResult payment)
        {
            return payment.Outcome switch
            {
                PaymentOutcome.Approved => DeviceCommandResult.Success(payment.CompletedAt),

                PaymentOutcome.Declined => DeviceCommandResult.Failure(
                    payment.ErrorCode ?? "Payment:Declined", payment.CompletedAt, payment.Detail),

                PaymentOutcome.Cancelled => DeviceCommandResult.Failure(
                    "Payment:Cancelled", payment.CompletedAt, payment.Detail),

                _ => DeviceCommandResult.Unknown(payment.CompletedAt, payment.Detail)
            };
        }

        private static bool IsUnroutable(BusinessException exception)
        {
            return exception.Code is DevicesErrorCodes.DeviceNotFound
                or DevicesErrorCodes.DeviceAdapterNotFound
                or DevicesErrorCodes.DeviceCommandPayloadInvalid;
        }

        private static string Trim(string? detail)
        {
            if (detail.IsNullOrWhiteSpace())
            {
                return "Bilinmeyen hata";
            }

            return detail!.Length > DeviceCommandConsts.MaxLastErrorLength
                ? detail.Substring(0, DeviceCommandConsts.MaxLastErrorLength)
                : detail;
        }

        /// <summary>
        /// Kiralanan işin, entity'ye bağlı kalmadan taşınan özeti. Cihaza gidilirken iş birimi
        /// kapalıdır; izlenen bir entity'yi o sınırın ötesine taşımak, kapanmış bir
        /// <c>DbContext</c>'e dokunmak demektir.
        /// </summary>
        private sealed record ClaimedCommand(
            Guid Id,
            Guid DeviceId,
            DeviceCommandType CommandType,
            string IdempotencyKey,
            string Payload);
    }
}
