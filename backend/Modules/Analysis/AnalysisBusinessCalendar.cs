using Core.Services;
using Shared.Primitives.Identifiers;

namespace Modules.Analysis;

internal static class AnalysisBusinessCalendar
{
    public static async Task<DateOnly> TodayAsync(ILegalEntityFinancialReadStore? store, TenantId tenantId,
        Guid legalEntityId, CancellationToken cancellationToken)
    {
        if (store is null) return DateOnly.FromDateTime(DateTime.UtcNow);
        var timeZoneId = await store.GetTimeZoneAsync(tenantId, new(legalEntityId), cancellationToken);
        if (string.IsNullOrWhiteSpace(timeZoneId))
            throw new AnalysisException("analysis.entity_business_timezone_unavailable", "The legal entity business timezone is unavailable.");
        try
        {
            var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
        }
        catch (TimeZoneNotFoundException exception)
        {
            throw new AnalysisException("analysis.entity_business_timezone_invalid", exception.Message);
        }
        catch (InvalidTimeZoneException exception)
        {
            throw new AnalysisException("analysis.entity_business_timezone_invalid", exception.Message);
        }
    }
}
