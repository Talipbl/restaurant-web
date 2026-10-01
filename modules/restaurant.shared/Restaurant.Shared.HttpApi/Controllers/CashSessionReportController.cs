using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers;

/// <summary>
/// Bulut bağlantısı gerektiren kasa mutabakat raporları. BranchBox HTTP assembly'sine bilinçli
/// olarak dahil edilmez; çevrimdışı kasa açma/kapama akışı rapor bağlantısından bağımsız kalır.
/// </summary>
[Area(SharedRemoteServiceConsts.ModuleName)]
[RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
[Route("api/shared/cash-sessions")]
public class CashSessionReportController : AbpControllerBase
{
    private readonly ICashSessionAppService _cashSessionAppService;

    public CashSessionReportController(ICashSessionAppService cashSessionAppService)
    {
        _cashSessionAppService = cashSessionAppService;
    }

    [HttpGet("report")]
    public Task<PagedResultDto<CashSessionReportItemDto>> GetSessionReportAsync(
        [FromQuery] GetCashSessionReportInput input)
    {
        return _cashSessionAppService.GetSessionReportAsync(input);
    }

    [HttpGet("report/cashier-comparison")]
    public Task<List<CashierComparisonDto>> GetCashierComparisonAsync(
        [FromQuery] GetCashSessionReportInput input)
    {
        return _cashSessionAppService.GetCashierComparisonAsync(input);
    }

    [HttpGet("report/export")]
    public async Task<FileContentResult> ExportSessionReportAsync(
        [FromQuery] GetCashSessionReportInput input)
    {
        var bytes = await _cashSessionAppService.ExportSessionReportAsync(input);
        return File(
            bytes,
            "text/csv; charset=utf-8",
            $"kasa-mutabakat-{input.FromBusinessDate:yyyy-MM-dd}-{input.ToBusinessDate:yyyy-MM-dd}.csv");
    }
}
