using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap.Payloads;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bölüm içeriğini kutuya uygulayan GENEL importer. Bölüme özel bir importer
/// yoksa motor bunu kullanır; özel importer yalnız özel yazım gerektiren bölümler içindir
/// (ör. int identity kimlikleri — K2).
///
/// <para>
/// <b>Kapsam kayıt defteri burada İZİN LİSTESİDİR.</b> Genel bir importer "gelen her tipi yaz"
/// derse, bulut yanlışlıkla <c>BranchBox</c> (kimlik hash'i) ya da başka bölümün tipini gönderse
/// onu da yazardı. Paketteki her tip: sınıflandırılmış, <c>Excluded</c> olmayan ve
/// <b>bu bölüme ait</b> olmak zorunda — değilse bölüm hiç uygulanmaz.
/// </para>
///
/// <para>
/// <b>Kapsam ikinci kez doğrulanır.</b> Paket şubeye daraltılmış üretiliyor, ama içerik tel
/// üzerinden geldiği için burada bir daha bakılıyor: satırda <c>TenantId</c> ya da
/// <c>OrganizationUnitId</c> sütunu varsa kutunun kapsamıyla eşleşmek zorunda. Sütuna bakılıyor,
/// arayüze değil — <c>OrderSequence</c> gibi <c>IMultiOrganizationUnit</c> uygulamayan ama şube
/// taşıyan tipler de böylece kapsanıyor.
/// </para>
/// </summary>
public class RowSectionImporter : ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;
    private readonly BootstrapSectionRegistry _registry;
    private readonly IDataFilter _dataFilter;

    public RowSectionImporter(
        IServiceProvider serviceProvider,
        BootstrapSectionRegistry registry,
        IDataFilter dataFilter)
    {
        _serviceProvider = serviceProvider;
        _registry = registry;
        _dataFilter = dataFilter;
    }

    public async Task<long> ImportAsync(
        string sectionName,
        BootstrapImportContext context,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        var section = JsonSerializer.Deserialize<BootstrapSectionContent>(content, BootstrapJson.Options)
            ?? throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                .WithData("Section", sectionName);

        // Önce bütün tipler doğrulanıyor, SONRA yazılıyor: izin dışı bir tip ancak üçüncü
        // kümede fark edilseydi, ilk ikisi çoktan izlemeye alınmış olurdu.
        var targets = new List<(Type Type, List<BootstrapRow> Rows)>();

        foreach (var (typeName, rows) in section.Entities)
        {
            targets.Add((ResolveAllowedType(sectionName, typeName), rows));
        }

        var applied = 0L;

        // Soft-delete filtresi kapalı: silinmiş bir satır mevcutken Find onu göremez, importer
        // "yok" sanıp ekler ve birincil anahtar çakışır. Şube filtresi kapalı: kapsamı bu sınıf
        // açıkça doğruluyor.
        using (_dataFilter.Disable<ISoftDelete>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            foreach (var (type, rows) in targets)
            {
                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_serviceProvider, type);
                var entityType = dbContext.Model.FindEntityType(type)!;

                foreach (var row in rows)
                {
                    EnsureInScopeRecursive(entityType, row, context);

                    var existing = dbContext.Find(type, BootstrapRowSerializer.ReadKey(entityType, row));

                    if (existing == null)
                    {
                        BootstrapRowSerializer.Insert(dbContext, entityType, row);
                    }
                    else
                    {
                        BootstrapRowSerializer.Update(dbContext, dbContext.Entry(existing), row);
                    }

                    applied++;
                }

                // Identity anahtarlı tablo varsa (OrderLine, K2) yazım IDENTITY_INSERT açıkken yapılır.
                await BootstrapIdentityInsert.SaveAsync(
                    dbContext, entityType, () => dbContext.SaveChangesAsync(cancellationToken), cancellationToken);
            }
        }

        return applied;
    }

    private Type ResolveAllowedType(string sectionName, string typeName)
    {
        var type = BootstrapDbContextResolver.ResolveType(typeName);

        if (type == null
            || !_registry.IsClassified(type)
            // Dışlanan tip de, başka kanalın taşıdığı tip de (kimlik) pakette KABUL EDİLMEZ:
            // kullanıcıyı ikinci bir yoldan yazmak, kimlik kanalının çözdüğü tuzaklara geri dönmek olurdu.
            || _registry.Resolve(type) is not { Kind: not (BootstrapSectionKind.Excluded or BootstrapSectionKind.ExternalChannel) } registration
            || !string.Equals(registration.SectionName, sectionName, StringComparison.Ordinal))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapSectionNotClassified)
                .WithData("EntityType", typeName)
                .WithData("Section", sectionName);
        }

        return type;
    }

    /// <summary>
    /// Kapsam kontrolü owned çocuklara da iner: menü/kampanya/reçetenin şube listesi bulutta bu
    /// şubeye daraltılır, ama içerik tel üzerinden geldiği için kutu bunu bir kez daha doğrular —
    /// listede komşu şube kalmışsa satır yazılmaz.
    /// </summary>
    private static void EnsureInScopeRecursive(IEntityType entityType, BootstrapRow row, BootstrapImportContext context)
    {
        EnsureInScope(entityType, row, context);

        foreach (var (navigationName, children) in row.Owned)
        {
            var target = entityType.FindNavigation(navigationName)?.TargetEntityType;

            if (target == null)
            {
                continue;
            }

            foreach (var child in children)
            {
                EnsureInScopeRecursive(target, child, context);
            }
        }
    }

    private static void EnsureInScope(IEntityType entityType, BootstrapRow row, BootstrapImportContext context)
    {
        if (TryRead<Guid?>(entityType, row, "TenantId", out var tenantId) && tenantId != context.TenantId)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("EntityType", entityType.ClrType.Name)
                .WithData("ExpectedTenantId", context.TenantId)
                .WithData("ActualTenantId", tenantId);
        }

        if (TryRead<Guid>(entityType, row, "OrganizationUnitId", out var organizationUnitId)
            && organizationUnitId != context.OrganizationUnitId)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("EntityType", entityType.ClrType.Name)
                .WithData("ExpectedOrganizationUnitId", context.OrganizationUnitId)
                .WithData("ActualOrganizationUnitId", organizationUnitId);
        }
    }

    private static bool TryRead<T>(IEntityType entityType, BootstrapRow row, string propertyName, out T? value)
    {
        value = default;

        var property = entityType.FindProperty(propertyName);

        if (property == null || !row.Values.TryGetValue(propertyName, out var element))
        {
            return false;
        }

        value = (T?)BootstrapRowSerializer.ReadValue(property, element);
        return true;
    }
}
