using Npgsql;

internal static class AnalysisWorkerDatabaseReadiness
{
    public static async Task WaitForSchemaAsync(string connectionString, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 60; attempt++)
        {
            try
            {
                await using var dataSource = NpgsqlDataSource.Create(connectionString);
                if (await IsReadyAsync(dataSource, cancellationToken)) return;
            }
            catch (NpgsqlException) when (attempt < 60)
            {
            }
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
        throw new InvalidOperationException("analysis.database_schema_not_ready");
    }

    public static async Task<bool> IsReadyAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select to_regclass('platform.tenant'), to_regclass('business_analysis.analysis_definition'), to_regclass('business_analysis.analysis_job')", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) && !reader.IsDBNull(0) && !reader.IsDBNull(1) && !reader.IsDBNull(2);
    }
}
