using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Entities
{
    /// <summary>
    /// Kiracının verdiği <b>cutover onayı</b>: hangi şubede, hangi kutu için, hangi süre içinde
    /// geçiş başlatılabilir.
    ///
    /// <para>
    /// <b>Host yürütür, kiracı izin verir</b> (ADR.md, 2026-09-12): şubenin yazmaya kapanması
    /// kiracının ticari kararıdır. Host <c>prepare</c> ve <c>activate</c>'i ancak geçerli bir onayla çalıştırır.
    /// </para>
    ///
    /// <para>
    /// <b><see cref="Restaurant.Shared.Organizations.IMultiOrganizationUnit"/> bilinçli olarak uygulanmaz:</b>
    /// onayı TÜKETEN host kullanıcısının şube kapsamı yoktur, şube filtresi onayı ondan gizlerdi. Şube
    /// yetkisi yazma anında <c>IOrganizationUnitScopeProvider.IsAccessibleAsync</c> ile ayrıca sorulur.
    /// </para>
    /// </summary>
    public class BranchBoxCutoverAuthorization : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        /// <summary>Onayın verildiği şube. Onay başka şube için kullanılamaz.</summary>
        public Guid OrganizationUnitId { get; private set; }

        public Guid BranchBoxId { get; private set; }

        public Guid ApprovedByUserId { get; private set; }

        public DateTime ApprovedAt { get; private set; }

        /// <summary>
        /// Onayın yeni bir geçiş BAŞLATMA süresi.
        ///
        /// <para>
        /// Pakete bağlandıktan sonra bu süre <b>tüketimi engellemez</b> (bkz.
        /// <see cref="EnsureConsumable"/>): aksi hâlde kilitli şube + süresi dolmuş onay, yalnız
        /// acil müdahaleyle çıkılabilen bir kilitlenme olurdu. Süre koda gömülü değil, ayardır.
        /// </para>
        /// </summary>
        public DateTime ExpiresAt { get; private set; }

        /// <summary>Onayın bağlandığı başlangıç paketi; <c>prepare</c> bunu yazar.</summary>
        public Guid? BoundPackageId { get; private set; }

        public DateTime? BoundAt { get; private set; }

        /// <summary>Onayın tüketildiği an — yani aktivasyonun yapıldığı an. Bir daha kullanılamaz.</summary>
        public DateTime? ConsumedAt { get; private set; }

        public DateTime? RevokedAt { get; private set; }

        public string? RevokeReason { get; private set; }

        /// <summary>Onay hâlâ bir geçişe hizmet edebiliyor mu (tüketilmemiş ve geri alınmamış).</summary>
        public bool IsOpen => ConsumedAt == null && RevokedAt == null;

        public bool IsBound => BoundPackageId.HasValue;

        protected BranchBoxCutoverAuthorization()
        {
        }

        public BranchBoxCutoverAuthorization(
            Guid id,
            Guid? tenantId,
            Guid organizationUnitId,
            Guid branchBoxId,
            Guid approvedByUserId,
            DateTime approvedAt,
            DateTime expiresAt) : base(id)
        {
            TenantId = tenantId;
            OrganizationUnitId = organizationUnitId;
            BranchBoxId = branchBoxId;
            ApprovedByUserId = approvedByUserId;
            ApprovedAt = approvedAt;
            ExpiresAt = expiresAt;
        }

        /// <summary>
        /// Onayı bir pakete bağlar. <b>Aynı onay yeniden bağlanabilir</b> (idempotent değil,
        /// yeniden bağlanabilir): teknik bir sebeple paket yeniden üretildiğinde kiracıyı her
        /// denemede yeniden onaya çağırmak geçişi imkânsız kılardı.
        /// </summary>
        public void BindToPackage(Guid packageId, DateTime now)
        {
            EnsureCanStart(now);

            BoundPackageId = packageId;
            BoundAt = now;
        }

        /// <summary>
        /// Onay yeni bir geçiş başlatmaya yetiyor mu: tüketilmemiş, geri alınmamış ve süresi
        /// dolmamış. Paket üretimi bunu şubeyi kilitlemeden ÖNCE sorar; süresi dolmuş onayla
        /// şube hiç kilitlenmez.
        /// </summary>
        public void EnsureCanStart(DateTime now)
        {
            EnsureUsable(now, requireWithinLifetime: true);
        }

        /// <summary>
        /// Onayı tüketir; aktivasyonla aynı iş biriminde çağrılır. Yalnız <paramref name="packageId"/>
        /// ile bağlı bir onay tüketilebilir — kutunun fiilen uyguladığı paket dışındaki bir onay,
        /// kiracının izin verdiği geçiş değildir.
        /// </summary>
        public void Consume(Guid packageId, DateTime now)
        {
            EnsureUsable(now, requireWithinLifetime: false);

            if (BoundPackageId != packageId)
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationPackageMismatch)
                    .WithData("AuthorizationId", Id)
                    .WithData("BoundPackageId", BoundPackageId)
                    .WithData("RequestedPackageId", packageId);
            }

            ConsumedAt = now;
        }

        /// <summary>
        /// Onayı geri alır. <c>prepare</c> başlamadan serbesttir; sonrasında da yeni bir geçiş
        /// başlatılmasını engeller, ama fiilen kilitli kalmış bir şubenin çıkış yolu
        /// <c>abort-cutover</c>'dır — geri alma tek başına kilidi açmaz.
        /// </summary>
        public void Revoke(string reason, DateTime now)
        {
            if (ConsumedAt.HasValue)
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationAlreadyConsumed)
                    .WithData("AuthorizationId", Id)
                    .WithData("ConsumedAt", ConsumedAt);
            }

            if (RevokedAt.HasValue)
            {
                return;
            }

            RevokedAt = now;
            RevokeReason = Check.NotNullOrWhiteSpace(
                reason, nameof(reason), BranchBoxCutoverAuthorizationConsts.MaxReasonLength);
        }

        /// <summary>
        /// Onayın <paramref name="organizationUnitId"/>/<paramref name="branchBoxId"/> ikilisine
        /// ait olduğunu doğrular. Kiracı sınırını EF filtresi korur; bu kontrol <b>şube ve kutu</b>
        /// sınırını korur.
        /// </summary>
        public void EnsureBelongsTo(Guid organizationUnitId, Guid branchBoxId)
        {
            if (OrganizationUnitId == organizationUnitId && BranchBoxId == branchBoxId)
            {
                return;
            }

            throw new BusinessException(SyncErrorCodes.CutoverAuthorizationScopeMismatch)
                .WithData("AuthorizationId", Id)
                .WithData("OrganizationUnitId", OrganizationUnitId)
                .WithData("BranchBoxId", BranchBoxId)
                .WithData("RequestedOrganizationUnitId", organizationUnitId)
                .WithData("RequestedBranchBoxId", branchBoxId);
        }

        private void EnsureUsable(DateTime now, bool requireWithinLifetime)
        {
            if (ConsumedAt.HasValue)
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationAlreadyConsumed)
                    .WithData("AuthorizationId", Id)
                    .WithData("ConsumedAt", ConsumedAt);
            }

            if (RevokedAt.HasValue)
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationRevoked)
                    .WithData("AuthorizationId", Id)
                    .WithData("RevokedAt", RevokedAt);
            }

            // Süre yalnız YENİ bir geçiş başlatmayı engeller; pakete bağlanmış onay, süresi dolsa
            // da tüketilebilir.
            if (requireWithinLifetime && now > ExpiresAt)
            {
                throw new BusinessException(SyncErrorCodes.CutoverAuthorizationExpired)
                    .WithData("AuthorizationId", Id)
                    .WithData("ExpiresAt", ExpiresAt);
            }
        }
    }

    public static class BranchBoxCutoverAuthorizationConsts
    {
        public const int MaxReasonLength = 512;

        /// <summary>Onay ömrünün ayar yoksa kullanılacak değeri; ayar varsa o kazanır.</summary>
        public const int DefaultLifetimeInHours = 24;
    }
}
