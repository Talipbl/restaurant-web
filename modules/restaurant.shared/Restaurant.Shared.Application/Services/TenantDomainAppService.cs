using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Permissions;

namespace Restaurant.Shared.MultiTenancy
{
    [Authorize(Policy = SharedPermissions.TenantDomains.Default)]
    public class TenantDomainAppService : AppService, ITenantDomainAppService
    {
        private readonly TenantDomainManager _tenantDomainManager;

        public TenantDomainAppService(TenantDomainManager tenantDomainManager)
        {
            _tenantDomainManager = tenantDomainManager;
        }

        public async Task<List<TenantDomainDto>> GetListAsync(Guid tenantId)
        {
            var domains = await _tenantDomainManager.GetListAsync(tenantId);
            return domains.Select(MapToDto).ToList();
        }

        [Authorize(Policy = SharedPermissions.TenantDomains.Create)]
        public async Task<TenantDomainDto> CreateAsync(CreateTenantDomainDto input)
        {
            var domain = await _tenantDomainManager.CreateAsync(input.TenantId, input.Hostname);
            return MapToDto(domain);
        }

        [Authorize(Policy = SharedPermissions.TenantDomains.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _tenantDomainManager.DeleteAsync(id);
        }

        [Authorize(Policy = SharedPermissions.TenantDomains.Create)]
        public async Task<TenantDomainDto> SetPrimaryAsync(Guid id)
        {
            var domain = await _tenantDomainManager.SetPrimaryAsync(id);
            return MapToDto(domain);
        }

        [Authorize(Policy = SharedPermissions.TenantDomains.Create)]
        public async Task<VerifyTenantDomainResultDto> VerifyAsync(Guid id)
        {
            var (domain, result) = await _tenantDomainManager.VerifyAsync(id);

            return new VerifyTenantDomainResultDto
            {
                Domain = MapToDto(domain),
                Success = result == DnsVerificationResult.Success,
                FailureReason = result switch
                {
                    DnsVerificationResult.Success => null,
                    DnsVerificationResult.RecordNotFound => L["Shared:TenantDomain:Verification:RecordNotFound", TenantDomainVerificationHelper.GetTxtRecordName(domain.Hostname)].Value,
                    DnsVerificationResult.ValueMismatch => L["Shared:TenantDomain:Verification:ValueMismatch"].Value,
                    DnsVerificationResult.Timeout => L["Shared:TenantDomain:Verification:Timeout"].Value,
                    _ => null
                }
            };
        }

        private static TenantDomainDto MapToDto(TenantDomain domain) => new()
        {
            Id = domain.Id,
            TenantId = domain.TenantId,
            Hostname = domain.Hostname,
            IsPrimary = domain.IsPrimary,
            Status = domain.Status,
            VerifiedAt = domain.VerifiedAt,
            LastCheckedAt = domain.LastCheckedAt,
            CreationTime = domain.CreationTime,
            TxtRecordName = TenantDomainVerificationHelper.GetTxtRecordName(domain.Hostname),
            TxtRecordValue = domain.VerificationToken
        };
    }
}
