using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Protocol;
using Restaurant.Sync.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Application.Services;

/// <summary>
/// Reçete ve satışa etki eden tanımları, tedarikçileri ve şubenin gönderilmiş satınalma
/// siparişlerini, başlangıç paketinin denenmiş EF satır serileştirme kurallarını kullanarak aktif
/// kutuya tam ayna olarak verir.
/// </summary>
public class DefinitionSyncAppService : AppService, IDefinitionSyncAppService
{
    private readonly IRepository<BranchBox, Guid> _boxRepository;
    private readonly BranchBoxManager _boxManager;
    private readonly BootstrapExportDefinitions _definitions;
    private readonly DefinitionChannelSections _channelSections;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;
    private readonly BranchBoxChannelHealthManager _channelHealthManager;
    private readonly IOptions<SyncProtocolOptions> _protocolOptions;

    private SyncProtocolRange ProtocolRange =>
        _protocolOptions.Value.Get(SyncProtocolChannel.Definition);

    public DefinitionSyncAppService(
        IRepository<BranchBox, Guid> boxRepository,
        BranchBoxManager boxManager,
        BootstrapExportDefinitions definitions,
        DefinitionChannelSections channelSections,
        IDataFilter dataFilter,
        ICurrentTenant currentTenant,
        BranchBoxChannelHealthManager channelHealthManager,
        IOptions<SyncProtocolOptions> protocolOptions)
    {
        _channelHealthManager = channelHealthManager;
        _protocolOptions = protocolOptions;
        _boxRepository = boxRepository;
        _boxManager = boxManager;
        _definitions = definitions;
        _channelSections = channelSections;
        _dataFilter = dataFilter;
        _currentTenant = currentTenant;
    }

    [AllowAnonymous]
    public async Task<DefinitionSyncBatchDto> GetDefinitionsAsync(DefinitionSyncRequestDto input)
    {
        if (!ProtocolRange.Accepts(input.ProtocolVersion))
        {
            return NotAccepted(false, ProtocolRange.Current);
        }

        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var box = await _boxRepository.FindAsync(input.BoxId);

            if (box == null)
            {
                return NotAccepted(false, input.ProtocolVersion);
            }

            if (box.Status == BranchBoxStatus.Revoked)
            {
                return NotAccepted(true, input.ProtocolVersion);
            }

            if (!await _boxManager.ValidateCredentialAsync(input.BoxId, input.Credential))
            {
                return NotAccepted(false, input.ProtocolVersion);
            }

            using (_currentTenant.Change(box.TenantId))
            {
                var batch = await BuildBatchAsync(box, input);

                // Sunulan özet kanalın hedefidir (bkz. ConfigurationSyncAppService).
                if (batch.IsEnabled && !string.IsNullOrEmpty(batch.Hash))
                {
                    await _channelHealthManager.RecordServedTargetAsync(
                        box, BranchBoxChannel.Definitions, batch.Hash);
                }

                return batch;
            }
        }
    }

    private async Task<DefinitionSyncBatchDto> BuildBatchAsync(
        BranchBox box, DefinitionSyncRequestDto input)
    {
        var now = Clock.Now;
        var enabled = await SettingProvider.IsTrueAsync(SyncSettings.DefinitionSyncEnabled);
        var response = new DefinitionSyncBatchDto
        {
            Accepted = true,
            IsEnabled = enabled,
            // Yanıt kutunun sürümüyle verilir: kutu kendi sürümüyle eşitlik kontrolü yapar.
            ProtocolVersion = input.ProtocolVersion,
            ServerTime = now,
            Version = now,
            BatchIndex = input.BatchIndex
        };

        if (!enabled)
        {
            return response;
        }

        var context = new BootstrapExportContext(
            GuidGenerator.Create(), box.Id, box.TenantId, box.OrganizationUnitId, now, null);
        var content = new DefinitionSnapshotContentDto();

        // Sıra kutudaki uygulama sırasıdır: tedarikçi-hammadde fiyatı hammadde tanımına,
        // sipariş tedarikçiye, transfer satırı hammadde tanımına yabancı anahtarla bağlı.
        foreach (var sectionName in new[]
                 {
                     DefinitionSyncConsts.IngredientsSection,
                     DefinitionSyncConsts.RecipesSection,
                     DefinitionSyncConsts.SuppliersSection,
                     DefinitionSyncConsts.PurchaseOrdersSection,
                     DefinitionSyncConsts.StockTransfersSection
                 })
        {
            var exporter = _channelSections.Find(sectionName)
                ?? _definitions.Find(sectionName)
                ?? throw new InvalidOperationException($"{sectionName} başlangıç bölümü tanımlı değil.");
            var section = await exporter.ExportAsync(context);
            content.Sections.Add(new DefinitionSnapshotSectionDto
            {
                Name = sectionName,
                RecordCount = section.RecordCount,
                Content = section.Content
            });
        }

        var bytes = DefinitionSnapshotSerializer.Serialize(content);
        response.Hash = DefinitionSnapshotSerializer.ComputeHash(bytes);

        if (input.BatchIndex == 0
            && string.Equals(input.KnownHash, response.Hash, StringComparison.Ordinal))
        {
            response.IsUnchanged = true;
            return response;
        }

        if (input.BatchIndex > 0
            && !string.Equals(input.ExpectedHash, response.Hash, StringComparison.Ordinal))
        {
            response.ResetRequired = true;
            response.BatchIndex = 0;
        }

        response.BatchCount = Math.Max(1,
            (int)Math.Ceiling(bytes.Length / (double)DefinitionSyncConsts.MaxBatchBytes));

        if (response.BatchIndex >= response.BatchCount)
        {
            response.ResetRequired = true;
            response.BatchIndex = 0;
        }

        var offset = response.BatchIndex * DefinitionSyncConsts.MaxBatchBytes;
        var length = Math.Min(DefinitionSyncConsts.MaxBatchBytes, bytes.Length - offset);
        response.Content = bytes.Skip(offset).Take(length).ToArray();

        return response;
    }

    // Aralık dışı retde bulutun sürümü döner: kutu bunu kendi sürümüyle karşılaştırıp "kutu güncellenmeli"
    // ile "bulut eski" durumlarını ayırır. Diğer retlerde kutunun kendi sürümü döner; kutu bunu sürüm
    // uyuşmazlığı saymaz.
    private DefinitionSyncBatchDto NotAccepted(bool isRevoked, int protocolVersion) => new()
    {
        Accepted = false,
        IsRevoked = isRevoked,
        ProtocolVersion = protocolVersion,
        ServerTime = Clock.Now
    };
}
