using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using Restaurant.Shared.Sync;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Şubeler arası stok transferini yönetir.
    /// Create, send, receive ve cancel adımları ayrı yürütülür.
    /// </summary>
    public class StockTransferAppService : AppService, IStockTransferAppService
    {
        private readonly IStockTransferRepository _stockTransferRepository;
        private readonly IIngredientRepository _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IStockBatchRepository _stockBatchRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly IBackgroundJobManager _backgroundJobManager;
        private readonly IBranchOperationGuard _branchOperationGuard;

        public StockTransferAppService(
            IStockTransferRepository stockTransferRepository,
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IStockBatchRepository stockBatchRepository,
            InventoryManager inventoryManager,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            IBackgroundJobManager backgroundJobManager,
            IBranchOperationGuard branchOperationGuard)
        {
            _branchOperationGuard = branchOperationGuard;
            _stockTransferRepository = stockTransferRepository;
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _stockBatchRepository = stockBatchRepository;
            _inventoryManager = inventoryManager;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _backgroundJobManager = backgroundJobManager;
        }

        [Authorize(Policy = InventoryPermissions.StockTransfers.View)]
        public async Task<StockTransferDto> GetAsync(Guid id)
        {
            var stockTransfer = await GetVisibleOrThrowAsync(id);
            return await BuildDtoAsync(stockTransfer);
        }

        [Authorize(Policy = InventoryPermissions.StockTransfers.View)]
        public async Task<PagedResultDto<StockTransferDto>> GetListAsync(GetStockTransferListDto input)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            var totalCount = await _stockTransferRepository.GetCountAsync(
                organizationUnitId: _currentOu.Id.Value,
                status: input.Status,
                fromDate: input.FromDate,
                toDate: input.ToDate);

            var stockTransfers = await _stockTransferRepository.GetListAsync(
                organizationUnitId: _currentOu.Id.Value,
                status: input.Status,
                fromDate: input.FromDate,
                toDate: input.ToDate,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (stockTransfers.Count == 0)
            {
                return new PagedResultDto<StockTransferDto>(totalCount, new List<StockTransferDto>());
            }

            var dtos = new List<StockTransferDto>();
            foreach (var stockTransfer in stockTransfers)
            {
                dtos.Add(await BuildDtoAsync(stockTransfer));
            }

            return new PagedResultDto<StockTransferDto>(totalCount, dtos);
        }

        [Authorize(Policy = InventoryPermissions.StockTransfers.Create)]
        [SyncCommand("CreateStockTransfer", "StockTransfer", AggregateIdFromResult = true)]
        public async Task<StockTransferDto> CreateAsync(CreateStockTransferDto input)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            var sourceOuId = _currentOu.Id.Value;

            // bkz. REST-321 - transfer belgesi kaynak şubeye yazılır.
            await _branchOperationGuard.EnsureBranchWritesAllowedAsync(sourceOuId);

            // Hedef şubenin var olduğunu doğrula - yoksa GetAsync EntityNotFoundException fırlatır.
            await _organizationUnitRepository.GetAsync(input.DestinationOrganizationUnitId);

            if (input.Lines.Count > 0)
            {
                var definitionIds = input.Lines.Select(l => l.IngredientDefinitionId).Distinct().ToList();
                var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id)))
                    .ToDictionary(d => d.Id);

                foreach (var line in input.Lines)
                {
                    if (!definitions.TryGetValue(line.IngredientDefinitionId, out var definition))
                    {
                        throw new EntityNotFoundException(typeof(IngredientDefinition), line.IngredientDefinitionId);
                    }

                    ValidateUnitCode(definition, line.UnitCode);
                }
            }

            var transferNumber = ReplayContext.Operation is { } replay
                ? replay.SourceResult.GetProperty("transferNumber").GetString()!
                : await GenerateTransferNumberAsync(sourceOuId);

            var stockTransfer = new StockTransfer(
                ReplayContext.Operation?.AggregateId ?? BranchCommandExecutionContext.Current?.AggregateId ?? GuidGenerator.Create(),
                sourceOuId, input.DestinationOrganizationUnitId, transferNumber, input.Notes);
            stockTransfer.AddLines(input.Lines.Select(l => (l.IngredientDefinitionId, l.SentQuantity, l.UnitCode)));

            await _stockTransferRepository.InsertAsync(stockTransfer);

            return await BuildDtoAsync(stockTransfer);
        }

        [Authorize(Policy = InventoryPermissions.StockTransfers.Send)]
        [SyncCommand("SendStockTransfer", "StockTransfer")]
        public async Task<StockTransferDto> SendAsync(Guid id)
        {
            var stockTransfer = await GetVisibleOrThrowAsync(id);

            // Gönderimi yalnızca kaynak şube yapabilir - belge Gönderildi'ye geçtikten sonra kaynak
            // şubenin üzerinde artık hiçbir kontrolü kalmaz (bkz. ReceiveAsync/CancelAsync).
            EnsureCurrentBranchIs(stockTransfer.SourceOrganizationUnitId, InventoryErrorCodes.StockTransferOnlySourceBranchCanSend);

            // bkz. REST-321 - satırsız bir transferde stok hareketi hiç oluşmaz ve guard
            // InventoryManager'a HİÇ uğramazdı; belgenin durumu yine de değişirdi.
            await _branchOperationGuard.EnsureBranchWritesAllowedAsync(stockTransfer.SourceOrganizationUnitId);

            // Kaynak şube ambient current OU'dan farklı olabilir; tüm okumalar ve yazmalar
            // burada açık OU ile, filtre kapalı yapılır.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var sourceIngredientIdsByDefinition = new Dictionary<Guid, Guid>();
                var unitCostsAtSendByDefinition = new Dictionary<Guid, decimal>();
                var requirements = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

                foreach (var line in stockTransfer.Lines)
                {
                    var sourceIngredient = await _inventoryManager.GetOrCreateIngredientAsync(line.IngredientDefinitionId, stockTransfer.SourceOrganizationUnitId);

                    sourceIngredientIdsByDefinition[line.IngredientDefinitionId] = sourceIngredient.Id;
                    unitCostsAtSendByDefinition[line.IngredientDefinitionId] = sourceIngredient.UnitCost;
                    requirements[sourceIngredient.Id] = (line.SentQuantity, line.UnitCode);
                }

                // Önce tüm satırların stoğu yeterli mi kontrol edilir; yetersizse hiçbir hareket oluşmaz
                // ve belge Taslak'ta kalır. Transfer eksi stok ayarına bakmaz, kontrol her zaman yapılır;
                // tek istisna bulut replay'i: gönderimi kutu kendi bakiyesiyle onayladı (spec 0003, CB-4c).
                var availability = InventoryManager.IsReplayingBranchDecision
                    ? new Dictionary<Guid, StockAvailabilityResult>()
                    : await _inventoryManager.CheckStockAvailabilityAsync(requirements);
                var insufficientIngredientIds = availability.Where(x => !x.Value.IsAvailable).Select(x => x.Key).ToList();

                if (insufficientIngredientIds.Count > 0)
                {
                    var ingredientNames = await _ingredientRepository.GetDefinitionNamesAsync(insufficientIngredientIds);

                    throw new BusinessException(InventoryErrorCodes.BulkInsufficientStock)
                        .WithData("Ingredients", string.Join(", ", ingredientNames));
                }

                stockTransfer.Send(CurrentUser.GetId(),
                    BranchCommandExecutionContext.Current?.OccurredAt ?? ReplayContext.GetOperationTime(Clock),
                    unitCostsAtSendByDefinition);
                await _stockTransferRepository.UpdateAsync(stockTransfer, autoSave: true);

                // Hangi parti(lerden) ne kadar çekildiği yalnızca ConsumeStockAsync çalıştıktan sonra
                // bilinir; Send yalnızca durum ve maliyet bilgisini dondurur.
                var sourceBatchAllocationsByDefinition = new Dictionary<Guid, List<StockBatchAllocationSnapshot>>();

                foreach (var line in stockTransfer.Lines)
                {
                    var sourceIngredientId = sourceIngredientIdsByDefinition[line.IngredientDefinitionId];

                    var transactions = await _inventoryManager.ConsumeStockAsync(
                        sourceIngredientId,
                        line.SentQuantity,
                        line.UnitCode,
                        StockTransactionType.Transfer,
                        referenceNumber: stockTransfer.TransferNumber,
                        notes: L["Note:TransferSent", stockTransfer.TransferNumber].Value);

                    sourceBatchAllocationsByDefinition[line.IngredientDefinitionId] =
                        await BuildBatchAllocationSnapshotsAsync(transactions);
                }

                stockTransfer.SetSourceBatchAllocations(sourceBatchAllocationsByDefinition);
                await _stockTransferRepository.UpdateAsync(stockTransfer, autoSave: true);
            }

            return await BuildDtoAsync(stockTransfer);
        }

        [Authorize(Policy = InventoryPermissions.StockTransfers.Receive)]
        [SyncCommand("ReceiveStockTransfer", "StockTransfer")]
        public async Task<StockTransferDto> ReceiveAsync(Guid id, ReceiveStockTransferDto input)
        {
            var stockTransfer = await GetVisibleOrThrowAsync(id);

            // Teslim almayı yalnızca hedef şube yapabilir - kaynak şube gönderdikten sonra bu
            // belge üzerinde artık hiçbir işlem yapamaz.
            EnsureCurrentBranchIs(stockTransfer.DestinationOrganizationUnitId, InventoryErrorCodes.StockTransferOnlyDestinationBranchCanReceive);

            var receivedQuantitiesByLineId = input.Lines.ToDictionary(l => l.LineId, l => l.ReceivedQuantity);

            stockTransfer.Receive(CurrentUser.GetId(),
                BranchCommandExecutionContext.Current?.OccurredAt ?? ReplayContext.GetOperationTime(Clock),
                receivedQuantitiesByLineId);

            await _stockTransferRepository.UpdateAsync(stockTransfer, autoSave: true);

            // Hedef şube ambient current OU'dan farklı olabilir; aynı nedenle burada da filtre kapatılır.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var receivedLines = stockTransfer.Lines.Where(l => l.ReceivedQuantity is > 0).ToList();
                var definitionIds = receivedLines.Select(l => l.IngredientDefinitionId).Distinct().ToList();
                var definitions = definitionIds.Count == 0
                    ? new Dictionary<Guid, IngredientDefinition>()
                    : (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

                foreach (var line in receivedLines)
                {
                    var destinationIngredient = await _inventoryManager.GetOrCreateIngredientAsync(line.IngredientDefinitionId, stockTransfer.DestinationOrganizationUnitId);
                    var definition = definitions[line.IngredientDefinitionId];

                    // UnitCostAtSend her zaman base-unit başınadır. AddStockAsync unitCost'u kendi
                    // çevirdiği için miktarı base unit'e biz çevirip öyle göndeririz.
                    var receivedQuantityInBase = definition.ConvertToBaseUnit(line.ReceivedQuantity!.Value, line.UnitCode);

                    var allocations = line.SourceBatchAllocations;

                    if (allocations.Count == 0)
                    {
                        // Bu özellik eklenmeden ÖNCE gönderilmiş bir transfer (parti bilgisi hiç
                        // yakalanmadı) - eskisi gibi tek parça, izlenmeyen kovaya yazılır.
                        await _inventoryManager.AddStockAsync(
                            destinationIngredient.Id,
                            receivedQuantityInBase,
                            definition.BaseUnit.Code,
                            StockTransactionType.Transfer,
                            unitCost: line.UnitCostAtSend,
                            referenceNumber: stockTransfer.TransferNumber,
                            notes: L["Note:TransferReceived", stockTransfer.TransferNumber].Value);

                        continue;
                    }

                    // Transferde parti bilgisi hedef şubeye taşınır. Kısmi teslimde oran uygulanır ve
                    // son parti kalan miktarı alır.
                    var sentQuantityInBase = definition.ConvertToBaseUnit(line.SentQuantity, line.UnitCode);
                    var ratio = sentQuantityInBase == 0 ? 0 : receivedQuantityInBase / sentQuantityInBase;
                    var remaining = receivedQuantityInBase;

                    for (var i = 0; i < allocations.Count; i++)
                    {
                        var allocation = allocations[i];
                        var isLast = i == allocations.Count - 1;
                        var portion = isLast
                            ? remaining
                            : Math.Min(Math.Round(allocation.Quantity * ratio, 4, MidpointRounding.AwayFromZero), remaining);

                        if (portion <= 0)
                        {
                            continue;
                        }

                        remaining -= portion;

                        await _inventoryManager.AddStockAsync(
                            destinationIngredient.Id,
                            portion,
                            definition.BaseUnit.Code,
                            StockTransactionType.Transfer,
                            unitCost: line.UnitCostAtSend,
                            referenceNumber: stockTransfer.TransferNumber,
                            notes: L["Note:TransferReceived", stockTransfer.TransferNumber].Value,
                            batchNumber: allocation.BatchNumber,
                            expirationDate: allocation.ExpirationDate);
                    }
                }

                // Bu transferdeki tüm malzeme tanımları tek job'ta yeniden hesaplanır.
                if (definitionIds.Count > 0)
                {
                    await _backgroundJobManager.EnqueueAsync<RecalculateRecipeCostsJobArgs>(new RecalculateRecipeCostsJobArgs
                    {
                        IngredientDefinitionIds = definitionIds
                    });
                }
            }

            return await BuildDtoAsync(stockTransfer);
        }

        [Authorize(Policy = InventoryPermissions.StockTransfers.Cancel)]
        [SyncCommand("CancelStockTransfer", "StockTransfer")]
        public async Task<StockTransferDto> CancelAsync(Guid id)
        {
            var stockTransfer = await GetVisibleOrThrowAsync(id);

            // İptal yalnızca hedef şube tarafından yapılabilir (bkz. ReceiveAsync ile aynı gerekçe) -
            // kaynak şube Taslak durumunda dahi tek taraflı iptal edemez, karar hedefe bırakılır.
            EnsureCurrentBranchIs(stockTransfer.DestinationOrganizationUnitId, InventoryErrorCodes.StockTransferOnlyDestinationBranchCanCancel);

            stockTransfer.Cancel();

            await _stockTransferRepository.UpdateAsync(stockTransfer);

            // İptal edilen transferin kaynak şubeden düşülen stoğu geri yüklenir.
            var restoredDefinitionIds = new List<Guid>();

            foreach (var line in stockTransfer.Lines)
            {
                if (line.ReceivedQuantity is null)
                {
                    // Kaynak şube ambient current OU'dan farklı olabilir; aynı nedenle burada da filtre kapatılır.
                    using (_dataFilter.Disable<IMultiOrganizationUnit>())
                    {
                        var sourceIngredient = await _inventoryManager.GetOrCreateIngredientAsync(line.IngredientDefinitionId, stockTransfer.SourceOrganizationUnitId);

                        await _inventoryManager.AddStockAsync(
                            sourceIngredient.Id,
                            line.SentQuantity,
                            line.UnitCode,
                            StockTransactionType.Transfer,
                            unitCost: line.UnitCostAtSend,
                            referenceNumber: stockTransfer.TransferNumber,
                            notes: L["Note:TransferCancelled", stockTransfer.TransferNumber].Value);

                        restoredDefinitionIds.Add(line.IngredientDefinitionId);
                    }
                }
            }

            // Bu iptaldeki tüm malzeme tanımları tek job'ta yeniden hesaplanır.
            if (restoredDefinitionIds.Count > 0)
            {
                await _backgroundJobManager.EnqueueAsync<RecalculateRecipeCostsJobArgs>(new RecalculateRecipeCostsJobArgs
                {
                    IngredientDefinitionIds = restoredDefinitionIds.Distinct().ToList()
                });
            }

            return await BuildDtoAsync(stockTransfer);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        /// <summary>
        /// StockTransfer IMultiOrganizationUnit uygulamadığından (bkz. entity XML doc) GetAsync
        /// otomatik OU filtresine tabi değildir - görünürlük burada AÇIKÇA doğrulanır: ambient OU
        /// kaynak veya hedef değilse belge yokmuş gibi davranılır.
        /// </summary>
        private async Task<StockTransfer> GetVisibleOrThrowAsync(Guid id)
        {
            var stockTransfer = await _stockTransferRepository.GetAsync(id);

            if (_currentOu.Id.HasValue &&
                stockTransfer.SourceOrganizationUnitId != _currentOu.Id.Value &&
                stockTransfer.DestinationOrganizationUnitId != _currentOu.Id.Value)
            {
                throw new EntityNotFoundException(typeof(StockTransfer), id);
            }

            return stockTransfer;
        }

        /// <summary>
        /// Send/Receive/Cancel eylemlerini o eylemin sahibi olan ŞUBEYLE (ambient current OU) sınırlar
        /// - GetVisibleOrThrowAsync yalnızca "kaynak VEYA hedef" görünürlüğünü sağlar, bu daha dar bir
        /// yetki kontrolüdür (bkz. çağıran metotlardaki gerekçe yorumları).
        /// </summary>
        private void EnsureCurrentBranchIs(Guid requiredOrganizationUnitId, string errorCode)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            if (_currentOu.Id.Value != requiredOrganizationUnitId)
            {
                throw new BusinessException(errorCode)
                    .WithData("CurrentOrganizationUnitId", _currentOu.Id.Value)
                    .WithData("RequiredOrganizationUnitId", requiredOrganizationUnitId);
            }
        }

        /// <summary>ConsumeStockAsync sonucundan taşınacak parti bilgisini çıkarır.</summary>
        private async Task<List<StockBatchAllocationSnapshot>> BuildBatchAllocationSnapshotsAsync(IEnumerable<StockTransaction> transactions)
        {
            var batchIds = transactions.Select(t => t.BatchId).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();

            if (batchIds.Count == 0)
            {
                return new List<StockBatchAllocationSnapshot>();
            }

            var batches = (await _stockBatchRepository.GetListAsync(b => batchIds.Contains(b.Id))).ToDictionary(b => b.Id);

            return transactions
                .Where(t => t.BatchId.HasValue)
                .Select(t => new StockBatchAllocationSnapshot
                {
                    BatchNumber = batches[t.BatchId!.Value].BatchNumber,
                    ExpirationDate = batches[t.BatchId.Value].ExpirationDate,
                    Quantity = Math.Abs(t.Quantity)
                })
                .ToList();
        }

        private void ValidateUnitCode(IngredientDefinition definition, string unitCode)
        {
            var isValid = unitCode == definition.BaseUnit.Code ||
                definition.UnitConversions.Any(c => c.AlternativeUnit.Code == unitCode);

            if (!isValid)
            {
                throw new BusinessException(InventoryErrorCodes.InvalidUnit)
                    .WithData("UnitCode", unitCode);
            }
        }

        /// <summary>Numara formatı: TR-{ŞubeKodu}-{yyyyMMdd}{4 haneli rastgele kod}.</summary>
        private async Task<string> GenerateTransferNumberAsync(Guid sourceOrganizationUnitId)
        {
            var branchCode = await GetBranchCodeAsync(sourceOrganizationUnitId);
            return $"TR-{branchCode}-{Clock.Now.Date:yyyyMMdd}{Guid.NewGuid().ToString("N")[..4].ToUpper()}";
        }

        private async Task<string> GetBranchCodeAsync(Guid organizationUnitId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);
            return OrganizationUnit.GetLastUnitCode(organizationUnit.Code);
        }

        private async Task<StockTransferDto> BuildDtoAsync(StockTransfer stockTransfer)
        {
            var definitionIds = stockTransfer.Lines.Select(l => l.IngredientDefinitionId).Distinct().ToList();
            var definitions = definitionIds.Count == 0
                ? new Dictionary<Guid, IngredientDefinition>()
                : (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            var ouIds = new List<Guid> { stockTransfer.SourceOrganizationUnitId, stockTransfer.DestinationOrganizationUnitId };
            var organizationUnits = (await _organizationUnitRepository.GetListAsync(o => ouIds.Contains(o.Id))).ToDictionary(o => o.Id);

            var dto = ObjectMapper.Map<StockTransfer, StockTransferDto>(stockTransfer);

            dto.SourceOrganizationUnitName = organizationUnits.TryGetValue(stockTransfer.SourceOrganizationUnitId, out var sourceOu) ? sourceOu.DisplayName : null;
            dto.DestinationOrganizationUnitName = organizationUnits.TryGetValue(stockTransfer.DestinationOrganizationUnitId, out var destinationOu) ? destinationOu.DisplayName : null;

            dto.Lines = stockTransfer.Lines.Select(line =>
            {
                var lineDto = ObjectMapper.Map<StockTransferLine, StockTransferLineDto>(line);

                if (definitions.TryGetValue(line.IngredientDefinitionId, out var definition))
                {
                    lineDto.IngredientName = definition.Name;
                    lineDto.IngredientCode = definition.Code;
                }

                return lineDto;
            }).ToList();

            dto.TotalLossAmount = dto.Lines.Sum(l => l.TransferLossAmount ?? 0);

            return dto;
        }
    }
}
