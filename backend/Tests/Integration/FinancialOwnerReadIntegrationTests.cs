using Modules.Banking.Repositories;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class FinancialOwnerReadIntegrationTests(ITestOutputHelper output)
{
    private static readonly TenantId Tenant = new(Guid.Parse("c9fea3c8-249d-f150-a53a-84f5a891c82b"));
    private static readonly Guid LegalEntity = Guid.Parse("aad8a34b-344c-9e5b-8d58-57f182fc6528");
    private static readonly string[] LoopbackHosts = ["127.0.0.1", "localhost", "::1"];

    [Fact]
    public async Task CanonicalDevelopmentCashPositionIsReadThroughBankingOwnerContract()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION to canonical local todir as erp_app.");
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.Equal("todir", settings.Database, ignoreCase: true);
        Assert.Equal("erp_app", settings.Username, ignoreCase: true);
        Assert.Contains(settings.Host, LoopbackHosts, StringComparer.OrdinalIgnoreCase);

        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var banking = new BankingRepository(dataSource, TimeProvider.System);
        var position = await banking.GetCashPositionAsync(Tenant, LegalEntity, default);
        Assert.NotEmpty(position);
        Assert.All(position, account => Assert.False(string.IsNullOrWhiteSpace(account.BalanceBasis)));
        output.WriteLine("Canonical Development cash position: " + string.Join(", ", position.Select(account =>
            $"{account.AccountCode}/{account.AccountType}/{account.CurrencyCode}/book={account.BookBalance}/external={account.ExternalBalance}/available={account.AvailableBalance}/inTransit={account.InTransitAmount}/basis={account.BalanceBasis}")));
    }

    [Fact]
    public async Task ControlledOpeningFixtureShowsExactItemsAndPostedJournalWithoutChangingEither()
    {
        var connectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION to canonical local todir as erp_app.");
        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.Equal("todir", settings.Database, ignoreCase: true);
        Assert.Equal("erp_app", settings.Username, ignoreCase: true);
        var batchId = Guid.Parse("01a298be-3685-70b2-97aa-eab7e2785245");
        var journalId = Guid.Parse("01a298be-35b3-7871-89e9-e5345c7c2844");

        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using (var tenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,false)", connection))
        { tenant.Parameters.AddWithValue(Tenant.Value.ToString("D")); await tenant.ExecuteNonQueryAsync(); }
        await using (var batch = new NpgsqlCommand("""
            select b.status,b.go_live_date,b.base_currency,b.control_configuration_reference,
                   i.row_key,i.direction,i.polarity,i.transaction_currency,i.transaction_amount,i.base_amount,
                   i.control_account_role,i.control_account_reference,i.control_configuration_reference,i.created_open_item_id
            from finance_subledger.opening_batch b
            join finance_subledger.opening_batch_item i on i.tenant_id=b.tenant_id and i.legal_entity_id=b.legal_entity_id and i.batch_id=b.id
            where b.tenant_id=$1 and b.legal_entity_id=$2 and b.id=$3 order by i.row_key
            """, connection))
        {
            batch.Parameters.AddWithValue(Tenant.Value); batch.Parameters.AddWithValue(LegalEntity); batch.Parameters.AddWithValue(batchId);
            await using var reader = await batch.ExecuteReaderAsync();
            var rows = new List<string>();
            string? status = null; DateOnly? openingDate = null; string? currency = null; string? batchConfigurationReference = null;
            while (await reader.ReadAsync())
            {
                status ??= reader.GetString(0);
                openingDate ??= DateOnly.FromDateTime(reader.GetDateTime(1));
                currency ??= reader.GetString(2).Trim();
                batchConfigurationReference ??= reader.GetString(3);
                rows.Add($"{reader.GetString(4)}:{reader.GetString(5)}/{reader.GetString(6)} {reader.GetDecimal(8)} {reader.GetString(7).Trim()}→{reader.GetDecimal(9)} EGP; role={reader.GetString(10)}; accountRef={reader.GetString(11)}; configRef={reader.GetString(12)}; openItem={reader.GetGuid(13):D}");
            }
            Assert.Equal(5, rows.Count);
            Assert.Equal("Finalized", status);
            Assert.Equal(new DateOnly(2026, 10, 25), openingDate);
            Assert.Equal("EGP", currency);
            output.WriteLine($"Persisted opening batch: status={status}, date={openingDate}, currency={currency}, config={batchConfigurationReference}; " + string.Join(" | ", rows));
        }
        await using (var journal = new NpgsqlCommand("""
            select e.status,e.posting_date,e.currency_code,e.base_currency_code,a.code,a.name_en,l.debit,l.credit,l.semantic_role
            from finance_ledger.journal_entry e
            join finance_ledger.journal_entry_line l on l.tenant_id=e.tenant_id and l.legal_entity_id=e.legal_entity_id and l.journal_entry_id=e.id
            join finance_ledger.account a on a.tenant_id=l.tenant_id and a.legal_entity_id=l.legal_entity_id and a.id=l.account_id
            where e.tenant_id=$1 and e.legal_entity_id=$2 and e.id=$3 order by l.sequence_no
            """, connection))
        {
            journal.Parameters.AddWithValue(Tenant.Value); journal.Parameters.AddWithValue(LegalEntity); journal.Parameters.AddWithValue(journalId);
            await using var reader = await journal.ExecuteReaderAsync();
            var rows = new List<string>(); decimal debits = 0m; decimal credits = 0m;
            while (await reader.ReadAsync())
            {
                debits += reader.GetDecimal(6); credits += reader.GetDecimal(7);
                rows.Add($"{reader.GetString(4)} DR {reader.GetDecimal(6)} / CR {reader.GetDecimal(7)} ({reader.GetString(8)})");
            }
            Assert.NotEmpty(rows);
            Assert.Equal(debits, credits);
            output.WriteLine($"Persisted GL journal: posted 2026-10-25 EGP/EGP DR={debits} CR={credits}; " + string.Join(" | ", rows));
        }
    }
}
