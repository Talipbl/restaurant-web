using Microsoft.EntityFrameworkCore;
using Restaurant.Sync.Entities;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - kutunun kurulum ekranına gösterdiği aktarım ilerlemesi.
///
/// <para>
/// İlerleme <b>bellekte değil koşu kaydından</b> okunuyor: kutu aktarımın ortasında yeniden
/// başlatılabilir ve bellekteki bir sayaç tam da operatörün "ne oluyor" diye baktığı anda
/// sıfırlanmış olurdu.
/// </para>
/// </summary>
public interface IBootstrapProgressProvider
{
    Task<BootstrapProgressDto> GetAsync(CancellationToken cancellationToken = default);
}

public class BootstrapProgressProvider : IBootstrapProgressProvider, ITransientDependency
{
    private readonly IRepository<BootstrapRun, Guid> _runRepository;

    public BootstrapProgressProvider(IRepository<BootstrapRun, Guid> runRepository)
    {
        _runRepository = runRepository;
    }

    public async Task<BootstrapProgressDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var queryable = await _runRepository.GetQueryableAsync();

        var run = await queryable
            .OrderByDescending(x => x.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (run == null)
        {
            return new BootstrapProgressDto();
        }

        return new BootstrapProgressDto
        {
            HasRun = true,
            PackageId = run.PackageId,
            Status = run.Status,
            StartedAt = run.StartedAt,
            CompletedAt = run.CompletedAt,
            FailureCode = run.FailureCode,
            AppliedSectionCount = run.Checkpoints.Count(x => x.IsApplied),
            AppliedRecordCount = run.Checkpoints.Sum(x => x.AppliedRecordCount),
            CurrentSectionName = run.Checkpoints
                .Where(x => !x.IsApplied && x.DownloadedChunkCount > 0)
                .Select(x => x.SectionName)
                .FirstOrDefault(),
            FinalWatermark = run.FinalWatermark,

            // Ayrı bir kolon tutulmuyor: "son ilerleme" checkpoint'lerin kendisinde zaten var ve
            // ikinci bir sayaç iki kaynağın ayrışması demek olurdu.
            LastAppliedAt = run.Checkpoints
                .Where(x => x.AppliedAt.HasValue)
                .Max(x => x.AppliedAt)
        };
    }
}

/// <summary>
/// Kurulum ekranının ihtiyacı olan kadarı. Bölüm ADLARI dışında içerik taşımaz: ekran
/// "ne kadar kaldı" sorusunu cevaplıyor, veriyi göstermiyor.
/// </summary>
public class BootstrapProgressDto
{
    /// <summary>Kutuda hiç aktarım koşusu var mı; yoksa kutu paketi henüz indirmemiştir.</summary>
    public bool HasRun { get; set; }

    public Guid? PackageId { get; set; }

    public BootstrapRunStatus? Status { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>Maskelenmiş hata kodu; payload veya kişisel veri taşımaz.</summary>
    public string? FailureCode { get; set; }

    public int AppliedSectionCount { get; set; }

    public long AppliedRecordCount { get; set; }

    /// <summary>İndirmesi başlamış ama henüz uygulanmamış bölüm; yoksa <c>null</c>.</summary>
    public string? CurrentSectionName { get; set; }

    /// <summary>
    /// bkz. REST-320 - paketin kapsadığı son an. Kutunun hangi ana kadar olan veriye sahip
    /// olduğunu söyler; REST-320 öncesi açılmış koşularda <c>null</c>.
    /// </summary>
    public DateTime? FinalWatermark { get; set; }

    /// <summary>
    /// bkz. REST-320 - en son bölümün uygulandığı an. "Aktarım ilerliyor mu, takıldı mı"
    /// sorusunu bu cevaplar: <see cref="StartedAt"/> eski ve bu değer de ilerlemiyorsa koşu
    /// duruyordur.
    /// </summary>
    public DateTime? LastAppliedAt { get; set; }
}
