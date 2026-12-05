using Microsoft.Extensions.Localization;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Inventory.Services;
using Restaurant.Products.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Geçişin hazırlık değerlendirmesi. Engeller geçişi durdurur: açık sipariş/adisyon, açık kasa
/// oturumu, açık iş günü, geçişe uygun olmayan kutu durumu ve şubede satışa açık ürün olmaması.
/// Uyarı durdurmaz: kutunun 1 adetlik satışta "yetersiz stok" diye reddedeceği ürün sayısı.
///
/// <para>
/// Kontrol <b>sunucuda</b> yapılır, kutunun beyanına güvenilmez. Kutu ağdan kopukken açtığı bir
/// adisyonu bildirememiş olabilir; ama cutover tanım gereği kutunun henüz yazma otoritesi
/// ALMADIĞI andır, dolayısıyla açık kayıtların tek kaynağı buluttur.
/// </para>
///
/// <para>
/// Rapor <b>sayı</b> döner, kayıt kimliği veya kişisel veri değil: "hangi kayıtlar engel"
/// sorusunun cevabı operatöre yeterli olmalı ama loglara adisyon içeriği düşmemelidir.
/// </para>
///
/// <para>
/// Stok uyarısı satış yolunun kuralıyla sayılır (<see cref="SaleStockRule"/>); "satışa açık ürün"
/// ölçütü satır ekleme yolunun ölçütüdür: şube satış kaydı açık, varyant ve ürün aktif
/// (<c>OrderAppService.EnsureProductAvailableForSaleAsync</c>).
/// </para>
/// </summary>
public class BootstrapCutoverPreconditionChecker : ITransientDependency
{
    private readonly IOpenOrderCountProvider _openOrderCountProvider;
    private readonly BusinessDayManager _businessDayManager;
    private readonly CashSessionManager _cashSessionManager;
    private readonly SaleStockRule _saleStockRule;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IDataFilter _dataFilter;
    private readonly IStringLocalizer<SyncResource> _localizer;

    public BootstrapCutoverPreconditionChecker(
        IOpenOrderCountProvider openOrderCountProvider,
        BusinessDayManager businessDayManager,
        CashSessionManager cashSessionManager,
        SaleStockRule saleStockRule,
        IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
        IRepository<ProductVariant, Guid> productVariantRepository,
        IRepository<Product, Guid> productRepository,
        IDataFilter dataFilter,
        IStringLocalizer<SyncResource> localizer)
    {
        _openOrderCountProvider = openOrderCountProvider;
        _businessDayManager = businessDayManager;
        _cashSessionManager = cashSessionManager;
        _saleStockRule = saleStockRule;
        _productOrganizationUnitRepository = productOrganizationUnitRepository;
        _productVariantRepository = productVariantRepository;
        _productRepository = productRepository;
        _dataFilter = dataFilter;
        _localizer = localizer;
    }

    /// <summary>Şubenin kapalı dönem sınırı: açık sipariş, açık kasa oturumu, açık iş günü.</summary>
    public virtual async Task<BootstrapCutoverPreconditionResult> CheckAsync(Guid organizationUnitId)
    {
        var openOrderCount = await _openOrderCountProvider.GetOpenOrderCountAsync(organizationUnitId);
        var openSessions = await _cashSessionManager.GetOpenSessionsForBranchAsync(organizationUnitId);
        var isDayOpen = await _businessDayManager.IsDayOpenAsync(organizationUnitId);

        return new BootstrapCutoverPreconditionResult(
            openOrderCount,
            openSessions.Count,
            isDayOpen);
    }

    /// <summary>
    /// Kutunun geçişe hazırlığı: kapalı dönem sınırı, kutu durumu, satışa açık ürün ve stok uyarısı.
    /// Çağıran kutunun kiracı bağlamındadır. Bütün sorgular şubeyi açıkça verdiği için şube filtresi
    /// burada kapatılır.
    /// </summary>
    public virtual async Task<BootstrapCutoverReadiness> EvaluateAsync(BranchBox box)
    {
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var preconditions = await CheckAsync(box.OrganizationUnitId);
            var saleEnabledVariantIds = await GetSaleEnabledVariantIdsAsync(box.OrganizationUnitId);

            int? insufficientStockProductCount = null;
            if (await _saleStockRule.IsEnforcedAsync())
            {
                insufficientStockProductCount = await _saleStockRule.CountProductsBlockedForSingleUnitAsync(
                    box.OrganizationUnitId, saleEnabledVariantIds);
            }

            var blockers = new List<string>();

            if (!IsEligibleBoxStatus(box.Status))
            {
                blockers.Add(BootstrapCutoverBlockers.BoxNotEnrolled);
            }

            blockers.AddRange(GetPreconditionBlockers(preconditions));

            if (saleEnabledVariantIds.Count == 0)
            {
                blockers.Add(BootstrapCutoverBlockers.NoSaleEnabledProducts);
            }

            return new BootstrapCutoverReadiness(
                preconditions,
                box.Status,
                saleEnabledVariantIds.Count,
                insufficientStockProductCount,
                blockers);
        }
    }

    /// <summary>
    /// Hazırlık değerlendirmesinde engel varsa açık bir iş hatası fırlatır; hata engelleri
    /// yerelleştirilmiş adlarıyla taşır. Uyarı geçişi durdurmaz.
    /// </summary>
    public virtual async Task EnsureSatisfiedAsync(BranchBox box)
    {
        var readiness = await EvaluateAsync(box);

        if (readiness.IsSatisfied)
        {
            return;
        }

        throw CreateFailure(box.OrganizationUnitId, readiness.Preconditions, readiness.Blockers);
    }

    /// <summary>
    /// Kapalı dönem sınırı sağlanmıyorsa açık bir iş hatası fırlatır. Sessiz veya kısmi geçiş
    /// YOKTUR: paket üretimi başlamadan durur.
    /// </summary>
    public virtual async Task EnsureSatisfiedAsync(Guid organizationUnitId)
    {
        var result = await CheckAsync(organizationUnitId);

        if (result.IsSatisfied)
        {
            return;
        }

        throw CreateFailure(organizationUnitId, result, GetPreconditionBlockers(result).ToList());
    }

    private BusinessException CreateFailure(
        Guid organizationUnitId,
        BootstrapCutoverPreconditionResult preconditions,
        IReadOnlyList<string> blockers)
    {
        var names = blockers.Select(code => _localizer[BootstrapCutoverBlockers.LocalizationKey(code)].Value);

        return new BusinessException(SyncErrorCodes.BootstrapCutoverPreconditionsFailed)
            .WithData("OrganizationUnitId", organizationUnitId)
            .WithData("OpenOrderCount", preconditions.OpenOrderCount)
            .WithData("OpenCashSessionCount", preconditions.OpenCashSessionCount)
            .WithData("IsBusinessDayOpen", preconditions.IsBusinessDayOpen)
            .WithData("Blockers", string.Join(", ", names));
    }

    private static IEnumerable<string> GetPreconditionBlockers(BootstrapCutoverPreconditionResult result)
    {
        if (result.OpenOrderCount > 0)
        {
            yield return BootstrapCutoverBlockers.OpenOrders;
        }

        if (result.OpenCashSessionCount > 0)
        {
            yield return BootstrapCutoverBlockers.OpenCashSessions;
        }

        if (result.IsBusinessDayOpen)
        {
            yield return BootstrapCutoverBlockers.BusinessDayOpen;
        }
    }

    /// <summary>Geçiş yalnız kaydolmuş, aktarımı düşmüş ya da aktarımı tamamlanmış kutuda başlar.</summary>
    private static bool IsEligibleBoxStatus(BranchBoxStatus status) =>
        status is BranchBoxStatus.Enrolled or BranchBoxStatus.Failed or BranchBoxStatus.Ready;

    /// <summary>Şubede satış kaydı açık, kendisi ve ürünü aktif varyantlar.</summary>
    private async Task<List<Guid>> GetSaleEnabledVariantIdsAsync(Guid organizationUnitId)
    {
        var links = await _productOrganizationUnitRepository.GetListAsync(
            x => x.OrganizationUnitId == organizationUnitId && x.IsAvailableForSale);

        var linkedVariantIds = links.Select(x => x.ProductVariantId).Distinct().ToList();

        if (linkedVariantIds.Count == 0)
        {
            return new List<Guid>();
        }

        var variants = await _productVariantRepository.GetListAsync(
            x => linkedVariantIds.Contains(x.Id) && x.IsActive);

        var productIds = variants.Select(x => x.ProductId).Distinct().ToList();

        var activeProductIds = (await _productRepository.GetListAsync(
                x => productIds.Contains(x.Id) && x.IsActive))
            .Select(x => x.Id)
            .ToHashSet();

        return variants
            .Where(x => activeProductIds.Contains(x.ProductId))
            .Select(x => x.Id)
            .ToList();
    }
}

/// <summary>
/// Kapalı dönem sınırının sonucu. Sayılar operatöre "neyi kapatmam gerekiyor"
/// sorusunu cevaplar; kayıt kimliği taşımaz.
/// </summary>
public sealed record BootstrapCutoverPreconditionResult(
    int OpenOrderCount,
    int OpenCashSessionCount,
    bool IsBusinessDayOpen)
{
    public bool IsSatisfied => OpenOrderCount == 0 && OpenCashSessionCount == 0 && !IsBusinessDayOpen;
}

/// <summary>
/// Hazırlık değerlendirmesinin sonucu. <see cref="InsufficientStockProductCount"/> stok kuralı
/// uygulanmıyorsa (stok takibi kapalı ya da eksi stok açık) <c>null</c>'dır.
/// </summary>
public sealed record BootstrapCutoverReadiness(
    BootstrapCutoverPreconditionResult Preconditions,
    BranchBoxStatus BoxStatus,
    int SaleEnabledProductCount,
    int? InsufficientStockProductCount,
    IReadOnlyList<string> Blockers)
{
    public bool IsSatisfied => Blockers.Count == 0;

    public BootstrapCutoverReadinessDto ToDto() => new()
    {
        OpenOrderCount = Preconditions.OpenOrderCount,
        OpenCashSessionCount = Preconditions.OpenCashSessionCount,
        IsBusinessDayOpen = Preconditions.IsBusinessDayOpen,
        BoxStatus = BoxStatus.ToString(),
        SaleEnabledProductCount = SaleEnabledProductCount,
        InsufficientStockProductCount = InsufficientStockProductCount,
        Blockers = Blockers.ToList(),
        IsSatisfied = IsSatisfied
    };
}
