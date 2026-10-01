using Restaurant.Devices.Entities;
using Restaurant.Shared.Organizations;
using System;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Devices.ChannelHealth
{
    /// <summary>
    /// bkz. REST-330 - kanal projeksiyonunu mevcut kutuların düz heartbeat alanlarından doldurur.
    ///
    /// <para>
    /// <b>İdempotent:</b> kanal satırı olan kutuya dokunmaz, yani seed tekrar çalıştırılınca
    /// ne yeni satır ne de canlı raporun üzerine eski veri yazılır. Rollout sırası: migration +
    /// bu backfill → gözlem → <c>Devices.ChannelHealth.Enabled</c>.
    /// </para>
    /// </summary>
    public class BranchBoxChannelHealthBackfillContributor : IDataSeedContributor, ITransientDependency
    {
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IDataFilter _dataFilter;

        public BranchBoxChannelHealthBackfillContributor(
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxChannelHealthManager channelHealthManager,
            IDataFilter dataFilter)
        {
            _boxRepository = boxRepository;
            _channelHealthManager = channelHealthManager;
            _dataFilter = dataFilter;
        }

        public async Task SeedAsync(DataSeedContext context)
        {
            // Seed kiracı başına çalışır; kiracı filtresi AÇIK kalır. Şube filtresi kapatılır:
            // seed'de aktif şube yoktur ve kutular bütün şubelerde doldurulmalıdır.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var boxes = await _boxRepository.GetListAsync(x => x.LastSeenAt != null);

                foreach (var box in boxes)
                {
                    await _channelHealthManager.BackfillFromLegacyAsync(box);
                }
            }
        }
    }
}
