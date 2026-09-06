using System.Globalization;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Clock;
using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Shared.Data;
using Restaurant.Sync.Outbox;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.BranchBox.Middlewares;

/// <summary>
/// Terminal kimliğini istek kapsamına yerleştirir ve terminal saatini kutunun otorite saatiyle
/// karşılaştırır. Sapma satış akışını durdurmaz; yönetici görünümü için kalıcılaştırılır.
/// </summary>
public sealed class TerminalClockMiddleware : IMiddleware, ITransientDependency
{
    public const string TerminalIdHeader = "X-BranchBox-Terminal-Id";
    public const string TerminalTimeHeader = "X-BranchBox-Terminal-Time";

    private readonly ICurrentTerminal _currentTerminal;
    private readonly IRepository<HardwareTerminal, Guid> _terminalRepository;
    private readonly IBranchBoxClock _clock;
    private readonly BranchBoxOptions _boxOptions;
    private readonly BranchBoxClockOptions _clockOptions;

    public TerminalClockMiddleware(
        ICurrentTerminal currentTerminal,
        IRepository<HardwareTerminal, Guid> terminalRepository,
        IBranchBoxClock clock,
        IOptions<BranchBoxOptions> boxOptions,
        IOptions<BranchBoxClockOptions> clockOptions)
    {
        _currentTerminal = currentTerminal;
        _terminalRepository = terminalRepository;
        _clock = clock;
        _boxOptions = boxOptions.Value;
        _clockOptions = clockOptions.Value;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || !context.Request.Headers.TryGetValue(TerminalIdHeader, out var terminalIdValue))
        {
            await next(context);
            return;
        }

        if (!Guid.TryParse(terminalIdValue.ToString(), out var terminalId)
            || !Guid.TryParse(_boxOptions.BoxId, out var boxId))
        {
            throw InvalidTerminal(terminalIdValue.ToString());
        }

        var terminal = await _terminalRepository.FindAsync(terminalId);
        if (terminal == null || !terminal.IsEnabled
            || terminal.OrganizationUnitId != _boxOptions.OrganizationUnitId
            || terminal.BranchBoxId != boxId)
        {
            throw InvalidTerminal(terminalId.ToString());
        }

        using (_currentTerminal.Change(terminal.Id, terminal.Name))
        {
            if (context.Request.Headers.TryGetValue(TerminalTimeHeader, out var terminalTimeValue)
                && DateTimeOffset.TryParse(
                    terminalTimeValue.ToString(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var terminalTime))
            {
                terminal.RecordClockObservation(
                    _clock.Now,
                    terminalTime.UtcDateTime,
                    _clockOptions.TerminalSkewWarningThreshold);
                await _terminalRepository.UpdateAsync(terminal);
            }

            await next(context);
        }
    }

    private static BusinessException InvalidTerminal(string value) =>
        new BusinessException(DevicesErrorCodes.TerminalInvalid).WithData("TerminalId", value);
}
