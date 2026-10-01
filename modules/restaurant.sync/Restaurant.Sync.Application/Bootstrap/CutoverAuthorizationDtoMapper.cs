using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;

namespace Restaurant.Sync.Bootstrap
{
    /// <summary>Kiracı ve host onay görünümleri için ortak DTO eşlemesi.</summary>
    public static class CutoverAuthorizationDtoMapper
    {
        public static CutoverAuthorizationDto Map(BranchBoxCutoverAuthorization authorization)
        {
            return new CutoverAuthorizationDto
            {
                Id = authorization.Id,
                OrganizationUnitId = authorization.OrganizationUnitId,
                BranchBoxId = authorization.BranchBoxId,
                ApprovedByUserId = authorization.ApprovedByUserId,
                ApprovedAt = authorization.ApprovedAt,
                ExpiresAt = authorization.ExpiresAt,
                BoundPackageId = authorization.BoundPackageId,
                BoundAt = authorization.BoundAt,
                ConsumedAt = authorization.ConsumedAt,
                RevokedAt = authorization.RevokedAt,
                RevokeReason = authorization.RevokeReason,
                IsOpen = authorization.IsOpen
            };
        }
    }
}
