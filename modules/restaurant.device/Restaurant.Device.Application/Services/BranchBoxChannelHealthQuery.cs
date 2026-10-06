using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Timing;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-330 - kiracı ve host yüzeylerinin ORTAK okuma yolu. İki yüzey yalnız
    /// filtre/yetki bakımından ayrılır; kutu sayfalama, değerlendirme ve DTO kurulumu tek yerde
    /// (<see cref="BranchBoxDtoFactory"/> ile aynı gerekçe: iki ekran aynı kanalı farklı
    /// göstermemeli).
    ///
    /// <para>
    /// Filtreler ÇAĞIRANDA ayarlanır; bu sınıf aldığı sorguyu yalnız daraltır.
    /// </para>
    /// </summary>
    public class BranchBoxChannelHealthQuery : ITransientDependency
    {
        /// <summary>
        /// Sayfa başına azami kutu. Her kutu için hedef sorgusu ve sekiz kanal değerlendirilir;
        /// istemcinin 1000 istemesi (ABP'nin genel tavanı) tek istekte binlerce kanal demek olurdu.
        /// </summary>
        public const int MaxBoxesPerPage = 50;

        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly IRepository<BranchBoxChannelHealthHistory, Guid> _historyRepository;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IObjectMapper<DevicesApplicationModule> _objectMapper;
        private readonly IAsyncQueryableExecuter _asyncExecuter;
        private readonly IClock _clock;

        public BranchBoxChannelHealthQuery(
            IRepository<BranchBox, Guid> boxRepository,
            IRepository<BranchBoxChannelHealthHistory, Guid> historyRepository,
            BranchBoxChannelHealthManager channelHealthManager,
            IObjectMapper<DevicesApplicationModule> objectMapper,
            IAsyncQueryableExecuter asyncExecuter,
            IClock clock)
        {
            _boxRepository = boxRepository;
            _historyRepository = historyRepository;
            _channelHealthManager = channelHealthManager;
            _objectMapper = objectMapper;
            _asyncExecuter = asyncExecuter;
            _clock = clock;
        }

        public virtual async Task<BranchBoxChannelHealthListResultDto> GetListAsync(
            GetBranchBoxChannelHealthListDto input,
            Guid? tenantId = null)
        {
            var query = await _boxRepository.GetQueryableAsync();
            query = query
                .WhereIf(tenantId.HasValue, x => x.TenantId == tenantId)
                .WhereIf(input.OrganizationUnitId.HasValue, x => x.OrganizationUnitId == input.OrganizationUnitId)
                .WhereIf(input.BranchBoxId.HasValue, x => x.Id == input.BranchBoxId);

            var totalCount = await _asyncExecuter.CountAsync(query);
            var boxes = await _asyncExecuter.ToListAsync(query
                .OrderBy(x => x.Name)
                .ThenBy(x => x.Id)
                .Skip(input.SkipCount)
                .Take(Math.Min(input.MaxResultCount, MaxBoxesPerPage)));

            var evaluations = await _channelHealthManager.EvaluateAsync(boxes);
            var now = _clock.Now;

            return new BranchBoxChannelHealthListResultDto
            {
                IsEnabled = true,
                TotalCount = totalCount,
                Items = boxes.Select(box => CreateSummary(box, evaluations[box.Id], now)).ToList()
            };
        }

        public virtual async Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid branchBoxId,
            GetBranchBoxChannelHealthHistoryDto input)
        {
            var query = (await _historyRepository.GetQueryableAsync())
                .Where(x => x.BranchBoxId == branchBoxId)
                .WhereIf(input.Channel.HasValue, x => x.Channel == input.Channel);

            var totalCount = await _asyncExecuter.CountAsync(query);
            var items = await _asyncExecuter.ToListAsync(query
                .OrderByDescending(x => x.OccurredAt)
                .Skip(input.SkipCount)
                .Take(Math.Min(input.MaxResultCount, BranchBoxChannelHealthConsts.MaxHistoryPerChannel)));

            return new PagedResultDto<BranchBoxChannelHealthHistoryDto>(
                totalCount,
                items.Select(x => _objectMapper.Map<BranchBoxChannelHealthHistory, BranchBoxChannelHealthHistoryDto>(x))
                    .ToList());
        }

        private BranchBoxHealthSummaryDto CreateSummary(
            BranchBox box,
            IReadOnlyList<BranchBoxChannelHealthView> views,
            DateTime now)
        {
            var channels = views.Select(CreateChannel).ToList();

            return new BranchBoxHealthSummaryDto
            {
                BranchBoxId = box.Id,
                TenantId = box.TenantId,
                OrganizationUnitId = box.OrganizationUnitId,
                Name = box.Name,
                Status = box.Status,
                IsOnline = box.IsOnline(now, BranchBoxConsts.DefaultOfflineThreshold),
                LastSeenAt = box.LastSeenAt,
                ReportedVersion = box.ReportedVersion,
                Channels = channels,

                // Raporlanmayan kanal (Unknown) kutunun rozetini belirlemez: yazılım ve sertifika
                // kanalı olmayan eski kutuda bu kanallar hep Unknown'dır ve rozet hep "bilinmiyor" kalırdı.
                WorstState = channels
                    .Where(x => x.State != BranchBoxChannelState.Unknown)
                    .Select(x => x.State)
                    .DefaultIfEmpty(BranchBoxChannelState.Unknown)
                    .Min()
            };
        }

        private BranchBoxChannelHealthDto CreateChannel(BranchBoxChannelHealthView view)
        {
            var dto = view.Health == null
                ? new BranchBoxChannelHealthDto { Channel = view.Channel }
                : _objectMapper.Map<BranchBoxChannelHealth, BranchBoxChannelHealthDto>(view.Health);

            dto.State = view.Evaluation.State;
            dto.IsDisabled = view.Evaluation.IsDisabled;
            dto.FullResyncRequired = view.Evaluation.FullResyncRequired;
            dto.TargetVersion = view.Evaluation.TargetVersion;
            dto.TargetSequence = view.Evaluation.TargetSequence;
            dto.SequenceLag = view.Evaluation.SequenceLag;

            return dto;
        }
    }
}
