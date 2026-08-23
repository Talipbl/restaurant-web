using Restaurant.Shared.Entities;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-219 - DayEndReport'un tek yazma yolu. Veri toplama/hesaplama (cross-module)
    /// BURADA DEĞİL, DayEndReportGenerator'dadır (Application katmanı) - bu sınıf yalnızca
    /// değişmezlik kuralını (bir BusinessDayId için en fazla bir rapor, "Regenerate" DIŞINDA hiçbir
    /// yoldan değiştirilemez) uygular.
    /// </summary>
    public class DayEndReportManager : DomainService
    {
        private readonly IRepository<DayEndReport, Guid> _reportRepository;

        public DayEndReportManager(IRepository<DayEndReport, Guid> reportRepository)
        {
            _reportRepository = reportRepository;
        }

        public virtual Task<DayEndReport?> FindByBusinessDayIdAsync(Guid businessDayId)
        {
            return _reportRepository.FirstOrDefaultAsync(r => r.BusinessDayId == businessDayId);
        }

        public virtual async Task<DayEndReport> GetByBusinessDayIdAsync(Guid businessDayId)
        {
            var report = await FindByBusinessDayIdAsync(businessDayId);

            if (report == null)
            {
                throw new BusinessException(SharedErrorCodes.DayEndReportNotFound)
                    .WithData("BusinessDayId", businessDayId);
            }

            return report;
        }

        public virtual async Task<DayEndReport> CreateAsync(
            Guid organizationUnitId,
            Guid businessDayId,
            DateOnly businessDate,
            DayEndReportData data,
            Guid generatedByUserId,
            DateTime generatedAt)
        {
            var existing = await FindByBusinessDayIdAsync(businessDayId);
            if (existing != null)
            {
                throw new BusinessException(SharedErrorCodes.DayEndReportAlreadyExists)
                    .WithData("BusinessDayId", businessDayId);
            }

            var report = new DayEndReport(
                GuidGenerator.Create(), organizationUnitId, businessDayId, businessDate, data, generatedByUserId, generatedAt);

            await _reportRepository.InsertAsync(report, autoSave: true);
            return report;
        }

        /// <summary>bkz. DayEndReport.ReplaceWithRegeneratedData - raporu değiştirmenin TEK, açıkça işaretli yolu.</summary>
        public virtual async Task<DayEndReport> RegenerateAsync(
            Guid businessDayId,
            DayEndReportData data,
            Guid regeneratedByUserId,
            DateTime regeneratedAt)
        {
            var report = await GetByBusinessDayIdAsync(businessDayId);
            report.ReplaceWithRegeneratedData(data, regeneratedByUserId, regeneratedAt);

            await _reportRepository.UpdateAsync(report, autoSave: true);
            return report;
        }
    }
}
