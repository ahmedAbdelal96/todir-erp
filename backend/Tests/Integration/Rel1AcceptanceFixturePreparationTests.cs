using System.Net;
using System.Net.Http.Json;
using Core.Authorization;
using Core.Entitlements;
using Core.Identity;
using Core.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class Rel1AcceptanceFixturePreparationTests(ITestOutputHelper output)
{
    private static readonly Guid TenantIdValue = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf101");
    private static readonly Guid EntityId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf102");
    private static readonly Guid BranchId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf103");
    private static readonly Guid OperatorIdentityId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf104");
    private static readonly Guid ReaderIdentityId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf105");
    private static readonly Guid OperatorMembershipId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf106");
    private static readonly Guid ReaderMembershipId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf107");
    private static readonly Guid OperatorRoleId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf108");
    private static readonly Guid ReaderRoleId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf109");
    private static readonly Guid DirectoryRoleId = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf110");
    private const string LoginDomain = "rel1-acceptance.local";
    private const string OperatorEmail = "operator@rel1-acceptance.local";
    private const string ReaderEmail = "reader@rel1-acceptance.local";
    private const string TenantSlug = "rel1-acceptance";
    private static readonly string[] LoopbackHosts = ["127.0.0.1", "localhost", "::1"];
    private static readonly string[] OperatingUse = ["Operating"];
    private static readonly string[] RequestedModules = ["accounting", "banking", "compliance", "invoicing", "tax"];

    private static readonly string[] OperatorPermissions =
    [
        "directory.party.read", "directory.party.create", "directory.party.edit",
        "catalog.product.read", "pricing.read", "pricing.simulate",
        "finbase.currency.read", "finbase.payment_term.read",
        "invoicing.customer_invoice.read", "invoicing.customer_invoice.create", "invoicing.customer_invoice.edit", "invoicing.customer_invoice.finalize",
        "invoicing.customer_invoice.cancel_draft", "invoicing.supplier_invoice.read", "invoicing.supplier_invoice.create", "invoicing.supplier_invoice.edit", "invoicing.supplier_invoice.finalize",
        "invoicing.credit_note.create", "invoicing.debit_note.create", "subledger.read", "subledger.application.create", "subledger.application.reverse", "subledger.reconciliation.read", "subledger.reconciliation.run", "subledger.opening.manage", "subledger.opening.post", "subledger.opening.finalize",
        "ledger.account.read", "ledger.account.manage", "ledger.journal.read", "ledger.period.read", "ledger.period.manage", "ledger.opening.read", "ledger.opening.manage", "ledger.opening.post",
        "ledger.mapping.read", "ledger.mapping.manage", "ledger.mapping.activate", "ledger.configuration.read", "ledger.configuration.manage", "ledger.general_journal.create", "ledger.general_journal.submit", "ledger.general_journal.approve", "ledger.general_journal.post", "ledger.entry.reverse",
        "accounting.reconciliation.read", "accounting.reconciliation.run", "accounting.opening.approve",
        "banking.accounts.read", "banking.accounts.create", "banking.accounts.activate", "banking.reconciliation.read", "banking.reconciliation.match", "banking.reconciliation.finalize", "banking.cash.read",
        "payments.read", "payments.account.read", "payments.account.manage", "payments.incoming.create", "payments.outgoing.create", "payments.complete_manual", "payments.reverse", "payments.cashbox.manage", "payments.cashbox.use",
        "tax.read", "tax.registration.read", "tax.registration.manage", "tax.party_profile.read", "tax.party_profile.manage", "tax.product_profile.read", "tax.product_profile.manage", "tax.policy.read", "tax.policy.manage", "tax.rule.read", "tax.rule.manage", "tax.rule.activate", "tax.capability.configure",
        "compliance.read", "compliance.configure", "compliance.submit", "compliance.reconcile", "compliance.cancel"
    ];

    [Fact]
    public async Task PreparesIsolatedAcceptanceScopeAndVerifiesAuthenticatedScopedAccess()
    {
        var adminConnectionString = Required("TODIR_P04_ADMIN_CONNECTION");
        var runtimeConnectionString = Required("TODIR_DATABASE_CONNECTION");
        var password = Required("TODIR_REL1_ACCEPTANCE_PASSWORD");
        var runtimeSettings = new NpgsqlConnectionStringBuilder(runtimeConnectionString);
        Assert.Equal("todir", runtimeSettings.Database, ignoreCase: true);
        Assert.Equal("erp_app", runtimeSettings.Username, ignoreCase: true);
        Assert.Contains(runtimeSettings.Host, LoopbackHosts, StringComparer.OrdinalIgnoreCase);

        await using var admin = new NpgsqlConnection(adminConnectionString);
        await admin.OpenAsync();
        await using (var tx = await admin.BeginTransactionAsync())
        {
            await using (var role = new NpgsqlCommand("set local role erp_owner", admin, tx)) await role.ExecuteNonQueryAsync();
            await using (var tenantScope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", admin, tx))
            { tenantScope.Parameters.AddWithValue(TenantIdValue.ToString("D")); await tenantScope.ExecuteNonQueryAsync(); }

            await ExecuteAsync(admin, tx, """
                insert into platform.tenant(id,slug,display_name,status,login_domain,normalized_login_domain,created_at,version)
                values($1,$2,'REL-1 isolated Development acceptance','Active',$3,$3,now(),1)
                on conflict(id) do nothing
                """, TenantIdValue, TenantSlug, LoginDomain);
            await ExecuteAsync(admin, tx, """
                insert into platform.legal_entity(id,tenant_id,code,legal_name,country_code,base_currency_code,timezone,locale,status,created_at,version)
                values($1,$2,'REL1','REL-1 Acceptance Entity','EG','EGP','Africa/Cairo','ar-EG','Active',now(),1)
                on conflict(id) do nothing
                """, EntityId, TenantIdValue);
            await ExecuteAsync(admin, tx, """
                insert into platform.branch(id,tenant_id,legal_entity_id,code,name,status,created_at,version)
                values($1,$2,$3,'REL1-MAIN','REL-1 Acceptance Branch','Active',now(),1)
                on conflict(id) do nothing
                """, BranchId, TenantIdValue, EntityId);

            await InsertIdentityAsync(admin, tx, OperatorIdentityId, OperatorMembershipId, "operator", "REL-1 Acceptance Operator", password);
            await InsertIdentityAsync(admin, tx, ReaderIdentityId, ReaderMembershipId, "reader", "REL-1 Acceptance Reader", password);
            await ExecuteAsync(admin, tx, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,'rel1-acceptance-operator','REL-1 Acceptance Operator',false,true,1) on conflict(id) do nothing", OperatorRoleId, TenantIdValue);
            await ExecuteAsync(admin, tx, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,'rel1-acceptance-reader','REL-1 Acceptance Reader',false,true,1) on conflict(id) do nothing", ReaderRoleId, TenantIdValue);
            await ExecuteAsync(admin, tx, "insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,'rel1-acceptance-directory','REL-1 Acceptance Directory Access',false,true,1) on conflict(id) do nothing", DirectoryRoleId, TenantIdValue);
            foreach (var permission in OperatorPermissions)
                await ExecuteAsync(admin, tx, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,$3) on conflict do nothing", TenantIdValue, OperatorRoleId, permission);
            await ExecuteAsync(admin, tx, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'compliance.read') on conflict do nothing", TenantIdValue, ReaderRoleId);
            await ExecuteAsync(admin, tx, "insert into platform.role_permission(tenant_id,role_id,permission_code) values($1,$2,'directory.party.read'),($1,$3,'directory.party.create') on conflict do nothing", TenantIdValue, DirectoryRoleId, DirectoryRoleId);
            await ExecuteAsync(admin, tx, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,'LegalEntity',$4) on conflict do nothing", TenantIdValue, OperatorMembershipId, OperatorRoleId, EntityId);
            await ExecuteAsync(admin, tx, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,'Tenant',null) on conflict do nothing", TenantIdValue, OperatorMembershipId, DirectoryRoleId);
            await ExecuteAsync(admin, tx, "insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id) values($1,$2,$3,'LegalEntity',$4) on conflict do nothing", TenantIdValue, ReaderMembershipId, ReaderRoleId, EntityId);
            await tx.CommitAsync();
        }

        await VerifyPersistedScopeAsync(admin);
        await VerifyBackendSubjectsAsync(runtimeConnectionString);
        var activatedModules = await ProvisionRequiredModulesAsync(runtimeConnectionString, admin);
        var ownerRecords = await PrepareOwnerRecordsAsync(runtimeConnectionString, password);
        await VerifyAcceptanceDatabaseAsync(admin);
        await VerifyAuthenticatedSessionAsync(runtimeConnectionString, password);
        output.WriteLine($"tenant={TenantIdValue:D}; legalEntity={EntityId:D}; branch={BranchId:D}");
        output.WriteLine($"operator={OperatorIdentityId:D}/{OperatorMembershipId:D}; reader={ReaderIdentityId:D}/{ReaderMembershipId:D}");
        output.WriteLine("operator scope=LegalEntity; permissions=" + string.Join(',', OperatorPermissions));
        output.WriteLine("operator scope=Tenant; permissions=directory.party.read,directory.party.create (Directory owner API scope)");
        output.WriteLine("reader scope=LegalEntity; permissions=compliance.read only");
        output.WriteLine("activated Platform modules=" + string.Join(',', activatedModules));
        output.WriteLine($"customer={ownerRecords.Customer:D}; supplier={ownerRecords.Supplier:D}; bank={ownerRecords.Bank:D}; cash={ownerRecords.Cash:D}");
        output.WriteLine("verified owner setup=12 open 2026 accounting periods, managed Ledger control accounts/mappings, Tax capability Disabled (no statutory rules/registration), ETA Sandbox configuration Disabled with Development test-only secret references");
    }

    private static async Task InsertIdentityAsync(NpgsqlConnection connection, NpgsqlTransaction tx, Guid identityId, Guid membershipId, string prefix, string displayName, string password)
    {
        var email = $"{prefix}@{LoginDomain}";
        await ExecuteAsync(connection, tx, """
            insert into platform.identity(id,tenant_id,email,normalized_email,login_prefix,name,email_verified,password_hash,status,created_at,security_stamp,version)
            values($1,$2,$3,upper($3),$4,$5,true,$6,'Active',now(),gen_random_uuid(),1)
            on conflict(id) do nothing
            """, identityId, TenantIdValue, email, prefix, displayName, IdentityConventions.HashPassword(password));
        await ExecuteAsync(connection, tx, """
            insert into platform.membership(id,tenant_id,identity_id,display_name,status,default_legal_entity_id,default_branch_id,locale,timezone,created_at,version)
            values($1,$2,$3,$4,'Active',$5,$6,'en','Africa/Cairo',now(),1)
            on conflict(id) do nothing
            """, membershipId, TenantIdValue, identityId, displayName, EntityId, BranchId);
    }

    private async Task VerifyPersistedScopeAsync(NpgsqlConnection admin)
    {
        await using var tx = await admin.BeginTransactionAsync();
        await using (var role = new NpgsqlCommand("set local role erp_owner", admin, tx)) await role.ExecuteNonQueryAsync();
        await using (var tenantScope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", admin, tx))
        { tenantScope.Parameters.AddWithValue(TenantIdValue.ToString("D")); await tenantScope.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand("""
            select t.slug,e.code,e.base_currency_code,count(distinct b.id),count(distinct m.id),count(distinct a.membership_id)
            from platform.tenant t join platform.legal_entity e on e.tenant_id=t.id
            join platform.branch b on b.tenant_id=e.tenant_id and b.legal_entity_id=e.id
            join platform.membership m on m.tenant_id=t.id and m.id in ($3,$4)
            join platform.membership_role_assignment a on a.tenant_id=t.id and a.membership_id=m.id and a.scope_type='LegalEntity' and a.scope_id=e.id
            where t.id=$1 and e.id=$2 group by t.slug,e.code,e.base_currency_code
            """, admin, tx);
        command.Parameters.AddWithValue(TenantIdValue); command.Parameters.AddWithValue(EntityId);
        command.Parameters.AddWithValue(OperatorMembershipId); command.Parameters.AddWithValue(ReaderMembershipId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(TenantSlug, reader.GetString(0)); Assert.Equal("REL1", reader.GetString(1)); Assert.Equal("EGP", reader.GetString(2).Trim());
        Assert.Equal(1, reader.GetInt64(3)); Assert.Equal(2, reader.GetInt64(4)); Assert.Equal(2, reader.GetInt64(5));
        await reader.DisposeAsync();
        await using var readiness = new NpgsqlCommand("select (select count(*) from platform.module_instance where tenant_id=$1 and status='Active'), exists(select 1 from platform.entitlement_snapshot where tenant_id=$1)", admin, tx);
        readiness.Parameters.AddWithValue(TenantIdValue);
        await using var readinessReader = await readiness.ExecuteReaderAsync();
        Assert.True(await readinessReader.ReadAsync());
        output.WriteLine($"active platform modules={readinessReader.GetInt64(0)}; signed entitlement present={readinessReader.GetBoolean(1)}");
        await readinessReader.DisposeAsync();
        await tx.CommitAsync();
    }

    private static async Task VerifyBackendSubjectsAsync(string runtimeConnectionString)
    {
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var store = new NpgsqlAuthorizationSubjectStore(dataSource, new Microsoft.AspNetCore.Http.HttpContextAccessor(), new AuthorizationSubjectCacheOptions(true));
        var authorizer = new PermissionAuthorizer();
        var operatorSubject = await store.LoadAsync(new TenantId(TenantIdValue), OperatorMembershipId);
        var readerSubject = await store.LoadAsync(new TenantId(TenantIdValue), ReaderMembershipId);
        Assert.NotNull(operatorSubject); Assert.NotNull(readerSubject);
        var scope = PermissionScope.ForLegalEntity(new TenantId(TenantIdValue), new LegalEntityId(EntityId));
        foreach (var permission in OperatorPermissions) Assert.True(authorizer.Authorize(operatorSubject!, permission, scope), $"operator missing {permission}");
        Assert.True(authorizer.Authorize(readerSubject!, "compliance.read", scope));
        Assert.False(authorizer.Authorize(readerSubject!, "compliance.configure", scope));
        Assert.False(authorizer.Authorize(readerSubject!, "compliance.submit", scope));
        Assert.False(authorizer.Authorize(readerSubject!, "compliance.reconcile", scope));
        Assert.False(authorizer.Authorize(readerSubject!, "compliance.cancel", scope));
    }

    private static async Task VerifyAuthenticatedSessionAsync(string runtimeConnectionString, string password)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", DevelopmentEntitlementSigning.SigningKey)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        var csrf = await csrfResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email = OperatorEmail, password }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var login = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginBody = await login.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("Authenticated", loginBody.GetProperty("state").GetString());
        Assert.Equal(TenantIdValue, loginBody.GetProperty("tenantId").GetGuid());
        using var session = await client.GetAsync("/api/v1/session");
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
        var body = await session.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.True(body.GetProperty("authenticated").GetBoolean());
        Assert.Equal(TenantIdValue, body.GetProperty("tenantId").GetGuid());
    }

    private static async Task<(Guid Customer, Guid Supplier, Guid Bank, Guid Cash)> PrepareOwnerRecordsAsync(string runtimeConnectionString, string password)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", DevelopmentEntitlementSigning.SigningKey)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        var token = await LoginAsync(client, password);

        var customer = await EnsurePartyAsync(client, token, "REL1 Acceptance Customer", "Customer");
        var supplier = await EnsurePartyAsync(client, token, "REL1 Acceptance Supplier", "Supplier");
        var bank = await EnsureTreasuryAccountAsync(client, token, "REL1-ACCEPTANCE-BANK", "REL-1 Acceptance Bank", "Bank", "EGP", "****1001");
        var cash = await EnsureTreasuryAccountAsync(client, token, "REL1-ACCEPTANCE-CASH", "REL-1 Acceptance Cash", "Cash", "EGP", null);
        await EnsureLedgerSetupAsync(client, token);
        await EnsureTaxCapabilityAsync(client, token);
        if (!await ComplianceConfigurationExistsAsync(runtimeConnectionString))
            await EnsureComplianceConfigurationAsync(client, token);
        return (customer, supplier, bank, cash);
    }

    private static async Task<bool> ComplianceConfigurationExistsAsync(string runtimeConnectionString)
    {
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        { scope.Parameters.AddWithValue(TenantIdValue.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using var exists = new NpgsqlCommand("select exists(select 1 from business_compliance.provider_configuration where tenant_id=$1 and legal_entity_id=$2 and country_code='EG' and provider_code='eta-einvoicing' and environment='Sandbox' and status='Disabled')", connection, transaction);
        exists.Parameters.AddWithValue(TenantIdValue); exists.Parameters.AddWithValue(EntityId);
        var result = (bool)(await exists.ExecuteScalarAsync() ?? false);
        await transaction.CommitAsync();
        return result;
    }

    private static async Task VerifyAcceptanceDatabaseAsync(NpgsqlConnection admin)
    {
        await using var transaction = await admin.BeginTransactionAsync();
        await using (var role = new NpgsqlCommand("set local role erp_owner", admin, transaction)) await role.ExecuteNonQueryAsync();
        await using (var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", admin, transaction))
        { scope.Parameters.AddWithValue(TenantIdValue.ToString("D")); await scope.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand("""
            select
              (select count(*) from foundation_directory.party where tenant_id=$1 and display_name in ('REL1 Acceptance Customer','REL1 Acceptance Supplier')),
              (select count(*) from finance_banking.treasury_account where tenant_id=$1 and legal_entity_id=$2 and code in ('REL1-ACCEPTANCE-BANK','REL1-ACCEPTANCE-CASH') and status='Active'),
              (select count(*) from finance_ledger.accounting_period where tenant_id=$1 and legal_entity_id=$2 and start_date >= date '2026-01-01' and end_date <= date '2026-12-31' and status='Open'),
              (select count(*) from finance_ledger.account where tenant_id=$1 and legal_entity_id=$2 and status='Active'),
              (select count(*) from finance_ledger.account_mapping_version where tenant_id=$1 and legal_entity_id=$2 and status='Active'),
              (select capability from foundation_tax.tax_capability_state where tenant_id=$1 and legal_entity_id=$2 and effective_from<=date '2026-06-01' and (effective_to is null or effective_to>date '2026-06-01') order by effective_from desc limit 1),
              (select status from business_compliance.provider_configuration where tenant_id=$1 and legal_entity_id=$2 and country_code='EG' and provider_code='eta-einvoicing' and environment='Sandbox')
            """, admin, transaction);
        command.Parameters.AddWithValue(TenantIdValue); command.Parameters.AddWithValue(EntityId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(2L, reader.GetInt64(0)); Assert.Equal(2L, reader.GetInt64(1)); Assert.Equal(12L, reader.GetInt64(2));
        Assert.True(reader.GetInt64(3) >= 30); Assert.True(reader.GetInt64(4) >= 30);
        Assert.Equal("Disabled", reader.GetString(5)); Assert.Equal("Disabled", reader.GetString(6));
        await reader.DisposeAsync();
        await transaction.CommitAsync();
    }

    private static async Task EnsureLedgerSetupAsync(HttpClient client, string csrf)
    {
        using var modeResponse = await client.GetAsync($"/api/v1/ledger/legal-entities/{EntityId:D}/mode");
        var modeBody = await modeResponse.Content.ReadAsStringAsync();
        Assert.True(modeResponse.StatusCode == HttpStatusCode.OK, $"Ledger mode read returned {(int)modeResponse.StatusCode}: {modeBody}");
        using var mode = System.Text.Json.JsonDocument.Parse(modeBody);
        if (mode.RootElement.GetProperty("version").GetInt64() > 0) return;

        using var setup = await PostWithCsrfAsync(client, csrf, $"/api/v1/ledger/legal-entities/{EntityId:D}/managed-setup",
            new { templateCode = "development-core", mode = "Managed", fiscalYearStart = "2026-01-01", fiscalYearEnd = "2026-12-31" },
            "rel1-fixture-ledger-setup:v1");
        var setupBody = await setup.Content.ReadAsStringAsync();
        Assert.True(setup.StatusCode == HttpStatusCode.Created, $"Managed Ledger setup returned {(int)setup.StatusCode}: {setupBody}");
        using var setupJson = System.Text.Json.JsonDocument.Parse(setupBody);
        Assert.True(setupJson.RootElement.GetProperty("initialized").GetBoolean());
        Assert.True(setupJson.RootElement.GetProperty("periodsCreated").GetInt32() >= 12);
    }

    private static async Task EnsureTaxCapabilityAsync(HttpClient client, string csrf)
    {
        using var listed = await client.GetAsync($"/api/v1/tax/legal-entities/{EntityId:D}/capability?at=2026-01-01");
        var listedBody = await listed.Content.ReadAsStringAsync();
        Assert.True(listed.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound, $"Tax capability read returned {(int)listed.StatusCode}: {listedBody}");
        if (listed.StatusCode == HttpStatusCode.OK && listedBody != "null") return;
        using var configured = await PutWithCsrfAsync(client, csrf, $"/api/v1/tax/legal-entities/{EntityId:D}/capability",
            new { capability = "Disabled", effectiveFrom = "2026-01-01" }, "rel1-fixture-tax-capability:v1");
        var configuredBody = await configured.Content.ReadAsStringAsync();
        Assert.True(configured.StatusCode == HttpStatusCode.OK, $"Tax capability setup returned {(int)configured.StatusCode}: {configuredBody}");
    }

    private static async Task EnsureComplianceConfigurationAsync(HttpClient client, string csrf)
    {
        using var configured = await PutWithCsrfAsync(client, csrf, "/api/v1/compliance/providers/egypt-eta", new
        {
            legalEntityId = EntityId, countryCode = "EG", providerCode = "eta-einvoicing", environment = "Sandbox",
            clientId = "rel1-local-simulated-provider", clientSecretReference = "development-test-only://rel1/eta-client-secret",
            signingCertificateReference = "development-test-only://rel1/eta-signing-certificate", enabled = false
        }, "rel1-fixture-compliance-config:v1");
        var body = await configured.Content.ReadAsStringAsync();
        Assert.True(configured.StatusCode == HttpStatusCode.OK, $"Local simulated ETA configuration returned {(int)configured.StatusCode}: {body}");
    }

    private static async Task<Guid> EnsurePartyAsync(HttpClient client, string csrf, string displayName, string role)
    {
        var search = Uri.EscapeDataString(displayName);
        using var listed = await client.GetAsync($"/api/v1/directory/parties?search={search}&page=1&pageSize=100");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        var list = await listed.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var match = list.GetProperty("items").EnumerateArray().FirstOrDefault(item =>
            string.Equals(item.GetProperty("displayName").GetString(), displayName, StringComparison.Ordinal));
        if (match.ValueKind == System.Text.Json.JsonValueKind.Object) return match.GetProperty("id").GetGuid();

        using var created = await PostWithCsrfAsync(client, csrf, "/api/v1/directory/parties", new
        {
            partyType = "Organization", displayName, legalName = displayName, countryCode = "EG", primaryLanguage = "ar", roles = new[] { role }
        }, $"rel1-fixture-party:{role.ToLowerInvariant()}:v1");
        var createdResponse = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.Created, $"Directory party creation returned {(int)created.StatusCode}: {createdResponse}");
        var body = await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return body.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> EnsureTreasuryAccountAsync(HttpClient client, string csrf, string code, string name, string type, string currency, string? maskedIdentifier)
    {
        var query = $"legalEntityId={EntityId:D}&search={Uri.EscapeDataString(code)}&page=1&pageSize=100";
        using var listed = await client.GetAsync($"/api/v1/banking/treasury-accounts?{query}");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        var list = await listed.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var match = list.GetProperty("items").EnumerateArray().FirstOrDefault(item =>
            string.Equals(item.GetProperty("code").GetString(), code, StringComparison.Ordinal));
        Guid id;
        long version;
        string status;
        if (match.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            id = match.GetProperty("id").GetGuid(); version = match.GetProperty("version").GetInt64(); status = match.GetProperty("status").GetString()!;
        }
        else
        {
            using var created = await PostWithCsrfAsync(client, csrf, "/api/v1/banking/treasury-accounts", new
            {
                legalEntityId = EntityId, branchId = BranchId, code, name, type, currencyPolicy = "SingleCurrency", currencyCode = currency,
                purpose = "REL-1 local acceptance fixture", liquidityClass = type == "Cash" ? "Cash" : "Bank",
                allowedUses = OperatingUse, maskedIdentifier, secretRef = (string?)null
            }, $"rel1-fixture-account:{code}:v1");
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var body = await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            id = body.GetProperty("id").GetGuid(); version = body.GetProperty("version").GetInt64(); status = body.GetProperty("status").GetString()!;
        }
        if (status != "Active")
        {
            using var activate = await PostWithCsrfAsync(client, csrf, $"/api/v1/banking/treasury-accounts/{id:D}/activate?legalEntityId={EntityId:D}",
                new { reason = "REL-1 isolated Development acceptance fixture", version }, $"rel1-fixture-account-activate:{code}:v1");
            Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
            var body = await activate.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal("Active", body.GetProperty("status").GetString());
        }
        return id;
    }

    private static async Task<string> LoginAsync(HttpClient client, string password)
    {
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        var csrf = await csrfResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var token = csrf.GetProperty("token").GetString()!;
        using var login = await PostWithCsrfAsync(client, token, "/api/v1/auth/login", new { email = OperatorEmail, password }, "rel1-fixture-login");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("Authenticated", body.GetProperty("state").GetString());
        Assert.Equal(TenantIdValue, body.GetProperty("tenantId").GetGuid());
        using var authenticatedCsrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, authenticatedCsrfResponse.StatusCode);
        var authenticatedCsrf = await authenticatedCsrfResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return authenticatedCsrf.GetProperty("token").GetString()!;
    }

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(HttpClient client, string token, string path, object body, string idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PutWithCsrfAsync(HttpClient client, string token, string path, object body, string idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task<IReadOnlyList<string>> ProvisionRequiredModulesAsync(string runtimeConnectionString, NpgsqlConnection admin)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", DevelopmentEntitlementSigning.SigningKey)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        var registry = factory.Services.GetRequiredService<IModuleRegistry>();
        var commands = factory.Services.GetRequiredService<NpgsqlModuleLifecycleCommandService>();
        var closure = new HashSet<string>(StringComparer.Ordinal);
        var activationOrder = new List<string>();
        var ordered = new HashSet<string>(StringComparer.Ordinal);
        void AddActivationOrder(string moduleId)
        {
            if (!ordered.Add(moduleId)) return;
            foreach (var dependency in registry.GetHardDependencies(moduleId)) AddActivationOrder(dependency);
            activationOrder.Add(moduleId);
        }
        void AddDependencies(string moduleId)
        {
            if (!closure.Add(moduleId)) return;
            foreach (var dependency in registry.GetHardDependencies(moduleId)) AddDependencies(dependency);
        }
        foreach (var moduleId in RequestedModules) { AddDependencies(moduleId); AddActivationOrder(moduleId); }

        var nowTicks = DateTimeOffset.UtcNow.UtcTicks;
        var now = new DateTimeOffset(nowTicks - nowTicks % 10, TimeSpan.Zero);
        var unsigned = new EntitlementSnapshot(new TenantId(TenantIdValue), 2, now, now.AddDays(365), "current",
            closure, new HashSet<string>(), new Dictionary<string, long>(), string.Empty);
        var signed = unsigned with { Signature = DevelopmentEntitlementSigning.Sign(unsigned) };
        await using (var tx = await admin.BeginTransactionAsync())
        {
            await using (var role = new NpgsqlCommand("set local role erp_owner", admin, tx)) await role.ExecuteNonQueryAsync();
            await using (var tenantScope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", admin, tx))
            { tenantScope.Parameters.AddWithValue(TenantIdValue.ToString("D")); await tenantScope.ExecuteNonQueryAsync(); }
            await using (var entitlement = new NpgsqlCommand("""
                insert into platform.entitlement_snapshot(tenant_id,snapshot_version,issued_at,valid_until,key_id,modules,features,limits,scopes,signature)
                values($1,$2,$3,$4,$5,$6::jsonb,$7::jsonb,$8::jsonb,'[]'::jsonb,$9)
                on conflict(tenant_id,snapshot_version) do nothing
                """, admin, tx))
            {
                entitlement.Parameters.AddWithValue(TenantIdValue); entitlement.Parameters.AddWithValue(signed.SnapshotVersion);
                entitlement.Parameters.AddWithValue(signed.IssuedAt); entitlement.Parameters.AddWithValue(signed.ValidUntil);
                entitlement.Parameters.AddWithValue(signed.KeyId); entitlement.Parameters.AddWithValue(System.Text.Json.JsonSerializer.Serialize(signed.Modules.Order(StringComparer.Ordinal)));
                entitlement.Parameters.AddWithValue("[]"); entitlement.Parameters.AddWithValue("{}"); entitlement.Parameters.AddWithValue(signed.Signature);
                await entitlement.ExecuteNonQueryAsync();
            }
            foreach (var moduleId in closure)
            {
                await using var insert = new NpgsqlCommand("insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version) select gen_random_uuid(),$1,$2,'tenant',null,'Requested',$3,1 where not exists(select 1 from platform.module_instance where tenant_id=$1 and module_id=$2 and scope_type='tenant' and scope_id is null)", admin, tx);
                insert.Parameters.AddWithValue(TenantIdValue); insert.Parameters.AddWithValue(moduleId); insert.Parameters.AddWithValue(registry.Find(moduleId).Version);
                await insert.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
        }

        var activated = new List<string>();
        var entitlementStore = factory.Services.GetRequiredService<IEntitlementSnapshotStore>();
        var entitlementVerifier = factory.Services.GetRequiredService<IEntitlementVerifier>();
        var persistedEntitlement = await entitlementStore.LoadLatestAsync(new TenantId(TenantIdValue));
        Assert.NotNull(persistedEntitlement);
        Assert.True(entitlementVerifier.Verify(persistedEntitlement!), "The locally signed acceptance entitlement must verify through the host's configured verifier.");
        foreach (var moduleId in activationOrder)
        {
            var manifest = registry.Find(moduleId);
            var instanceId = await ReadModuleInstanceIdAsync(runtimeConnectionString, moduleId);
            var result = await commands.ActivateAsync(new TenantId(TenantIdValue), instanceId, OperatorIdentityId, OperatorMembershipId,
                $"rel1-fixture-activate:{moduleId}:v2");
            if (result.ModuleStatus == ModuleInstanceStatus.AwaitingGoLive.ToString())
                result = await commands.GoLiveAsync(new TenantId(TenantIdValue), instanceId, OperatorIdentityId, OperatorMembershipId,
                    $"rel1-fixture-go-live:{moduleId}:v2");
            Assert.Equal(ModuleInstanceStatus.Active.ToString(), result.ModuleStatus);
            if (manifest.Purchasable) Assert.Contains(moduleId, signed.Modules);
            activated.Add(moduleId);
        }
        return activated;
    }

    private static async Task<Guid> ReadModuleInstanceIdAsync(string runtimeConnectionString, string moduleId)
    {
        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, tx))
        { context.Parameters.AddWithValue(TenantIdValue.ToString("D")); await context.ExecuteNonQueryAsync(); }
        await using var command = new NpgsqlCommand("select id from platform.module_instance where tenant_id=$1 and module_id=$2 and scope_type='tenant'", connection, tx);
        command.Parameters.AddWithValue(TenantIdValue); command.Parameters.AddWithValue(moduleId);
        var result = (Guid?)await command.ExecuteScalarAsync() ?? throw new InvalidOperationException($"Platform module fixture missing for {moduleId}.");
        await tx.CommitAsync();
        return result;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        for (var index = 0; index < values.Length; index++) command.Parameters.AddWithValue(values[index]);
        await command.ExecuteNonQueryAsync();
    }

    private static string Required(string key) => Environment.GetEnvironmentVariable(key)
        ?? throw new InvalidOperationException($"Set {key} for the REL-1 Development fixture preparation.");
}
