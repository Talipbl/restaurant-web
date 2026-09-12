using Restaurant.Shared.Data;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Bootstrap
{
    /// <summary>
    /// bkz. REST-322 - cutover onayının tek yazma/okuma yolu.
    ///
    /// <para>
    /// Onayın yaşam döngüsü: <c>Approve → (prepare) Bind → (activate) Consume</c>, yan dal
    /// <c>Revoke</c>. Kuralların hepsi burada ve entity'de; uygulama servisleri ince kalır.
    /// </para>
    /// </summary>
    public class CutoverAuthorizationManager : DomainService, ITransientDependency
    {
        private readonly IRepository<BranchBoxCutoverAuthorization, Guid> _repository;
        private readonly IOrganizationUnitScopeProvider _organizationUnitScopeProvider;
        private readonly ISettingProvider _settingProvider;
        private readonly ICurrentTenant _currentTenant;

        public CutoverAuthorizationManager(
            IRepository<BranchBoxCutoverAuthorization, Guid> repository,
            IOrganizationUnitScopeProvider organizationUnitScopeProvider,
            ISettingProvider settingProvider,
            ICurrentTenant currentTenant)
        {
            _repository = repository;
            _organizationUnitScopeProvider = organizationUnitScopeProvider;
            _settingProvider = settingProvider;
            _currentTenant = currentTenant;
        }

        /// <summary>
        /// Kiracı onayı verir. Onayı veren <b>o şubeye erişebilen</b> kişi olmak zorundadır
        /// (kabul kriteri 2): kutu izinleri kiracı genelinde tanımlı olduğu için, şube kapsamı
        /// izinden değil OU erişiminden gelir. Bu kontrol olmasaydı bir şube müdürü başka şubenin
        /// kutusuna onay verebilirdi.
        /// </summary>
        public virtual async Task<BranchBoxCutoverAuthorization> ApproveAsync(
            Guid organizationUnitId,
            Guid branchBoxId,
            Guid approvedByUserId)
        {
            if (!await _organizationUnitScopeProvider.IsAccessibleAsync(organizationUnitId))
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationBranchNotAccessible)
                    .WithData("OrganizationUnitId", organizationUnitId);
            }

            // Bir kutu için tek açık onay bulunur; ikincisi hangi onayın tüketileceğini
            // belirsiz kılardı.
            var existing = await FindOpenAsync(branchBoxId);

            if (existing != null)
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationAlreadyOpen)
                    .WithData("BranchBoxId", branchBoxId)
                    .WithData("AuthorizationId", existing.Id);
            }

            var now = Clock.Now;

            var authorization = new BranchBoxCutoverAuthorization(
                GuidGenerator.Create(),
                _currentTenant.Id,
                organizationUnitId,
                branchBoxId,
                approvedByUserId,
                now,
                now.AddHours(await GetLifetimeInHoursAsync()));

            return await _repository.InsertAsync(authorization, autoSave: true);
        }

        /// <summary>
        /// Onayı geri alır. Tüketilmiş onay geri alınamaz; hâlihazırda kilitli bir şubenin çıkış
        /// yolu REST-321'deki <c>abort-cutover</c>'dır.
        /// </summary>
        public virtual async Task<BranchBoxCutoverAuthorization> RevokeAsync(Guid authorizationId, string reason)
        {
            var authorization = await _repository.GetAsync(authorizationId);

            if (!await _organizationUnitScopeProvider.IsAccessibleAsync(authorization.OrganizationUnitId))
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationBranchNotAccessible)
                    .WithData("OrganizationUnitId", authorization.OrganizationUnitId);
            }

            authorization.Revoke(reason, Clock.Now);

            return await _repository.UpdateAsync(authorization, autoSave: true);
        }

        /// <summary>
        /// <c>prepare</c> yolunda: açık onayı bulur, kapsamını doğrular ve üretilen pakete bağlar.
        ///
        /// <para>
        /// Teknik nedenle yeni paket üretilirse <b>aynı onay</b> yeniden bağlanır (kabul kriteri 7).
        /// Kiracıyı her denemede yeniden onaya çağırmak, ağ arızası olan bir kurulumda geçişi
        /// fiilen imkânsız kılardı.
        /// </para>
        /// </summary>
        public virtual async Task<BranchBoxCutoverAuthorization> BindToPackageAsync(
            Guid organizationUnitId,
            Guid branchBoxId,
            Guid packageId)
        {
            var authorization = await GetOpenOrThrowAsync(organizationUnitId, branchBoxId);

            authorization.BindToPackage(packageId, Clock.Now);

            return await _repository.UpdateAsync(authorization, autoSave: true);
        }

        /// <summary>
        /// <c>activate</c> yolunda: pakete bağlı onayı tüketir. <b>Aktivasyonla aynı iş biriminde</b>
        /// çağrılır; eşzamanlı iki aktivasyonda onay yalnız bir kez tüketilir çünkü kaydın
        /// <c>ConcurrencyStamp</c>'i ikinci yazımı reddeder (kabul kriteri 6).
        /// </summary>
        public virtual async Task<BranchBoxCutoverAuthorization> ConsumeAsync(
            Guid organizationUnitId,
            Guid branchBoxId,
            Guid packageId)
        {
            var authorization = await GetOpenOrThrowAsync(organizationUnitId, branchBoxId);

            authorization.Consume(packageId, Clock.Now);

            return await _repository.UpdateAsync(authorization, autoSave: true);
        }

        /// <summary>
        /// Geçişi hâlâ taşıyabilecek onay. Süresi dolmuş olabilir — süre kontrolü kullanım
        /// yerinde, kullanım TÜRÜNE göre yapılır (başlatma mı, tüketim mi).
        /// </summary>
        public virtual async Task<BranchBoxCutoverAuthorization?> FindOpenAsync(Guid branchBoxId)
        {
            var candidates = await _repository.GetListAsync(x =>
                x.BranchBoxId == branchBoxId && x.ConsumedAt == null && x.RevokedAt == null);

            return candidates.OrderByDescending(x => x.ApprovedAt).FirstOrDefault();
        }

        public virtual async Task<List<BranchBoxCutoverAuthorization>> GetListForBoxAsync(Guid branchBoxId)
        {
            var list = await _repository.GetListAsync(x => x.BranchBoxId == branchBoxId);

            return list.OrderByDescending(x => x.ApprovedAt).ToList();
        }

        private async Task<BranchBoxCutoverAuthorization> GetOpenOrThrowAsync(
            Guid organizationUnitId,
            Guid branchBoxId)
        {
            var authorization = await FindOpenAsync(branchBoxId)
                ?? throw new BusinessException(SyncErrorCodes.CutoverAuthorizationMissing)
                    .WithData("BranchBoxId", branchBoxId)
                    .WithData("OrganizationUnitId", organizationUnitId);

            // Kiracı sınırını EF filtresi korur; şube/kutu sınırı burada korunur.
            authorization.EnsureBelongsTo(organizationUnitId, branchBoxId);

            return authorization;
        }

        private async Task<int> GetLifetimeInHoursAsync()
        {
            var raw = await _settingProvider.GetOrNullAsync(SyncSettings.CutoverAuthorizationLifetimeInHours);

            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours) && hours > 0
                ? hours
                : BranchBoxCutoverAuthorizationConsts.DefaultLifetimeInHours;
        }
    }
}
