using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.Entities;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Devices.Tests;

/// <summary>
/// Enrollment kutuyu <c>Enrolled</c>'da bırakır; aktif kutu isteyen testler kutuyu bu yardımcıyla
/// entity geçişleriyle (aktarım başladı → hazır → aktif) <c>Active</c> yapar.
///
/// <para>
/// Geçiş onayı, paket ve şube sahipliği yazılmaz: eski aktarımsız enrollment da sahiplik yazmıyordu,
/// testlerin gördüğü kutu aynı kalır. Geçişin kendisini sınayan test bu yardımcıyı kullanmamalı.
/// </para>
/// </summary>
public static class BranchBoxTestActivation
{
    /// <summary>Kayıtlı kutuyu çağıranın kiracı bağlamında okuyup <c>Active</c> olarak kaydeder.</summary>
    public static async Task ActivateAsync(IServiceProvider serviceProvider, Guid boxId)
    {
        var unitOfWorkManager = serviceProvider.GetRequiredService<IUnitOfWorkManager>();
        var repository = serviceProvider.GetRequiredService<IRepository<BranchBox, Guid>>();
        var clock = serviceProvider.GetRequiredService<IClock>();

        using (var uow = unitOfWorkManager.Begin())
        {
            var box = await repository.GetAsync(boxId);
            Activate(box, clock.Now);
            await repository.UpdateAsync(box, autoSave: true);
            await uow.CompleteAsync();
        }
    }

    /// <summary>Henüz kaydedilmemiş, kimliği verilmiş kutuyu bellekte <c>Active</c> yapar.</summary>
    public static void Activate(BranchBox box, DateTime now)
    {
        box.BeginBootstrap(now);
        box.MarkBootstrapReady(now);
        box.Activate(now);
    }
}
