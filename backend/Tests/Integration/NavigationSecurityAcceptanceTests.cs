using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Entitlements;
using Core.Identity;
using Core.IndustryProfiles;
using Core.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Primitives.Identifiers;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores")]
public sealed class NavigationSecurityAcceptanceTests : DatabaseIntegrationTestBase
{
    private static readonly string[] DefaultAllowedUses = ["Operating"];
    private static readonly string[] HandoverUnresolvedItems = ["Replace two damaged tiles"];
    private static readonly string[] HandoverObligations = ["Retainage release remains pending"];
    private static readonly byte[] EntitlementTestKey = Encoding.UTF8.GetBytes("local-disposable-entitlement-acceptance-key");

    private static string GetAdminConnectionString()
    {
        var conn = Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_ADMIN_CONNECTION")
            ?? Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION");

        if (string.IsNullOrWhiteSpace(conn))
        {
            throw new InvalidOperationException(
                "CRITICAL SAFETY VIOLATION: An explicitly configured disposable acceptance environment is required. " +
                "Set TODIR_ACCEPTANCE_ADMIN_CONNECTION or TODIR_P04_ADMIN_CONNECTION to a verified disposable database.");
        }

        // Explicit disposable authorization check is strictly mandatory
        if (!string.Equals(Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_DISPOSABLE"), "true", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "CRITICAL SAFETY VIOLATION: Explicit disposable authorization is required. Set TODIR_ACCEPTANCE_DISPOSABLE=true.");
        }

        var builder = new NpgsqlConnectionStringBuilder(conn);
        var db = builder.Database ?? string.Empty;

        // Target database name must contain 'acceptance' or 'test'
        if (!db.Contains("acceptance", StringComparison.OrdinalIgnoreCase) &&
            !db.Contains("test", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"CRITICAL SAFETY VIOLATION: Refusing to run tests against database '{db}'. Target database must contain 'acceptance' or 'test'.");
        }

        return conn;
    }

    private static string SignEntitlement(TenantId tenantId, long version, DateTimeOffset issuedAt,
        DateTimeOffset validUntil, IReadOnlyCollection<string> modules, IReadOnlyCollection<string> features,
        IReadOnlyDictionary<string, long> limits)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            tenant = tenantId.Value,
            snapshot = version,
            issued = issuedAt,
            valid = validUntil,
            modules = modules.OrderBy(value => value, StringComparer.Ordinal),
            features = features.OrderBy(value => value, StringComparer.Ordinal),
            limits = limits.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
        });
        return Convert.ToBase64String(HMACSHA256.HashData(EntitlementTestKey, Encoding.UTF8.GetBytes(canonical)));
    }

    private static string GetAppConnectionString(string adminConn)
    {
        var appConn = Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_APP_CONNECTION")
            ?? Environment.GetEnvironmentVariable("TODIR_APP_CONNECTION");

        if (!string.IsNullOrWhiteSpace(appConn))
        {
            var adminBuilder = new NpgsqlConnectionStringBuilder(adminConn);
            var appBuilder = new NpgsqlConnectionStringBuilder(appConn);
            if (!string.Equals(adminBuilder.Host, appBuilder.Host, StringComparison.OrdinalIgnoreCase) ||
                adminBuilder.Port != appBuilder.Port ||
                !string.Equals(adminBuilder.Database, appBuilder.Database, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"CRITICAL SAFETY VIOLATION: Target mismatch between admin connection ({adminBuilder.Host}:{adminBuilder.Port}/{adminBuilder.Database}) and app connection ({appBuilder.Host}:{appBuilder.Port}/{appBuilder.Database}).");
            }
            return appConn;
        }

        var appPassword = Environment.GetEnvironmentVariable("TODIR_APP_PASSWORD")
            ?? Environment.GetEnvironmentVariable("TODIR_RUNTIME_PASSWORD");

        if (string.IsNullOrWhiteSpace(appPassword))
        {
            throw new InvalidOperationException(
                "CRITICAL SAFETY VIOLATION: Application database credentials must be explicitly configured via TODIR_ACCEPTANCE_APP_CONNECTION or TODIR_APP_PASSWORD.");
        }

        return new NpgsqlConnectionStringBuilder(adminConn)
        {
            Username = "erp_app",
            Password = appPassword
        }.ConnectionString;
    }

    // -------------------------------------------------------------------------
    // SECTION A: Controlled Active -> ReadOnly / WindDown Lifecycle Transitions
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Inventory_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // 1. In Active state: create warehouse WH_SEC_01 succeeds
        var wh1Res = await fixture.PostAsync(client, $"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses", new
        {
            code = "WH_SEC_01",
            name = "Security Test Warehouse 1",
            locationMode = "WarehouseOnly",
            branchId = fixture.BranchA1
        });
        Assert.Equal(HttpStatusCode.Created, wh1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_inventory.warehouse where tenant_id = '{fixture.Tenant.Value}' and code = 'WH_SEC_01'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition Inventory to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'inventory';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload for WH_SEC_02: rejected with HTTP 403 module.lifecycle_readonly
        var wh2Res = await fixture.PostAsync(client, $"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses", new
        {
            code = "WH_SEC_02",
            name = "Security Test Warehouse 2",
            locationMode = "WarehouseOnly",
            branchId = fixture.BranchA1
        });
        Assert.Equal(HttpStatusCode.Forbidden, wh2Res.StatusCode);
        var errDoc = await wh2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Verify zero prohibited DB state changes
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_inventory.warehouse where tenant_id = '{fixture.Tenant.Value}' and code = 'WH_SEC_02'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads continue to succeed
        var readRes = await client.GetAsync($"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    [Fact]
    public async Task Ledger_ActiveToWindDown_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // 1. In Active state: create account 1001 succeeds
        var acc1Res = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/accounts", new
        {
            code = "1001",
            nameAr = "الصندوق الرئيسي",
            nameEn = "Main Cash",
            type = "Asset",
            subtype = "CashAndEquivalents",
            allowDirectPosting = true
        });
        Assert.Equal(HttpStatusCode.Created, acc1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from finance_ledger.account where tenant_id = '{fixture.Tenant.Value}' and code = '1001'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition Ledger to WindDown
        var setWindDownSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'WindDown' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'ledger';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setWindDownSql);

        // 3. Exact same user, permission, and valid payload for 1002: rejected with HTTP 403 module.lifecycle_readonly
        var acc2Res = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/accounts", new
        {
            code = "1002",
            nameAr = "صندوق المبيعات",
            nameEn = "Sales Cash",
            type = "Asset",
            subtype = "CashAndEquivalents",
            allowDirectPosting = true
        });
        Assert.Equal(HttpStatusCode.Forbidden, acc2Res.StatusCode);
        var errDoc = await acc2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_wind_down", errDoc.GetProperty("code").GetString());

        // 4. Verify DB state unchanged
        await using (var cmd = new NpgsqlCommand($"select count(*) from finance_ledger.account where tenant_id = '{fixture.Tenant.Value}' and code = '1002'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/ledger/legal-entities/{fixture.EntityA}/accounts");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    [Fact]
    public async Task CRM_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var key1 = $"lead-act-{Guid.NewGuid():N}";
        // 1. In Active state: create lead succeeds
        var lead1Res = await fixture.PostAsync(client, $"/api/v1/crm/legal-entities/{fixture.EntityA}/leads", new
        {
            legalEntityId = fixture.EntityA,
            displayName = "Active State Test Lead",
            companyName = "Active Company",
            email = "active@test.local",
            phone = "+201000000001",
            source = "Direct",
            priority = "Normal"
        }, key1);
        Assert.Equal(HttpStatusCode.Created, lead1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_crm.lead where tenant_id = '{fixture.Tenant.Value}' and display_name = 'Active State Test Lead'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition CRM to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'crm';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload: rejected with HTTP 403 module.lifecycle_readonly
        var key2 = $"lead-ro-{Guid.NewGuid():N}";
        var lead2Res = await fixture.PostAsync(client, $"/api/v1/crm/legal-entities/{fixture.EntityA}/leads", new
        {
            legalEntityId = fixture.EntityA,
            displayName = "ReadOnly State Test Lead",
            companyName = "ReadOnly Company",
            email = "readonly@test.local",
            phone = "+201000000002",
            source = "Direct",
            priority = "Normal"
        }, key2);
        Assert.Equal(HttpStatusCode.Forbidden, lead2Res.StatusCode);
        var errDoc = await lead2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Verify DB state unchanged
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_crm.lead where tenant_id = '{fixture.Tenant.Value}' and display_name = 'ReadOnly State Test Lead'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/crm/legal-entities/{fixture.EntityA}/leads");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    [Fact]
    public async Task Banking_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // 1. In Active state: create treasury account succeeds
        var acct1Res = await fixture.PostAsync(client, "/api/v1/banking/treasury-accounts", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "BANK_SEC_01",
            name = "Security Bank Account 1",
            type = "Bank",
            currencyPolicy = "SingleCurrency",
            currencyCode = "EGP",
            purpose = "Operations",
            liquidityClass = "Immediate",
            allowedUses = DefaultAllowedUses,
            maskedIdentifier = "****1234"
        });
        Assert.Equal(HttpStatusCode.Created, acct1Res.StatusCode);
        var createdAcct = await acct1Res.Content.ReadFromJsonAsync<JsonElement>();
        var accountId = createdAcct.GetProperty("id").GetString()!;

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from finance_banking.treasury_account where tenant_id = '{fixture.Tenant.Value}' and code = 'BANK_SEC_01'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition Banking to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'banking';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload for BANK_SEC_02: rejected with HTTP 403 module.lifecycle_readonly
        var acct2Res = await fixture.PostAsync(client, "/api/v1/banking/treasury-accounts", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "BANK_SEC_02",
            name = "Security Bank Account 2",
            type = "Bank",
            currencyPolicy = "SingleCurrency",
            currencyCode = "EGP",
            purpose = "Operations",
            liquidityClass = "Immediate",
            allowedUses = DefaultAllowedUses,
            maskedIdentifier = "****1234"
        });
        Assert.Equal(HttpStatusCode.Forbidden, acct2Res.StatusCode);
        var errDoc = await acct2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Verify DB state unchanged
        await using (var cmd = new NpgsqlCommand($"select count(*) from finance_banking.treasury_account where tenant_id = '{fixture.Tenant.Value}' and code = 'BANK_SEC_02'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/banking/treasury-accounts/{accountId}?legalEntityId={fixture.EntityA}");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    [Fact]
    public async Task Accounting_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // 1. In Active state (with commercial entitlement snapshot): save statement definition succeeds
        var stmt1Res = await fixture.PutAsync(client, $"/api/v1/accounting/legal-entities/{fixture.EntityA}/statement-definitions", new
        {
            code = "DEF_SEC_01",
            kind = "BalanceSheet",
            lines = new[]
            {
                new
                {
                    code = "L1",
                    nameAr = "الأصول",
                    nameEn = "Assets",
                    sequence = 1,
                    lineKind = "MappedAccounts",
                    accountType = "Asset"
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, stmt1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_accounting.financial_statement_definition where tenant_id = '{fixture.Tenant.Value}' and code = 'DEF_SEC_01'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition Accounting to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'accounting';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload for DEF_SEC_02: rejected with HTTP 403 module.lifecycle_readonly
        var stmt2Res = await fixture.PutAsync(client, $"/api/v1/accounting/legal-entities/{fixture.EntityA}/statement-definitions", new
        {
            code = "DEF_SEC_02",
            kind = "BalanceSheet",
            lines = new[]
            {
                new
                {
                    code = "L1",
                    nameAr = "الأصول",
                    nameEn = "Assets",
                    sequence = 1,
                    lineKind = "MappedAccounts",
                    accountType = "Asset"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Forbidden, stmt2Res.StatusCode);
        var errDoc = await stmt2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Verify DB state unchanged
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_accounting.financial_statement_definition where tenant_id = '{fixture.Tenant.Value}' and code = 'DEF_SEC_02'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/accounting/legal-entities/{fixture.EntityA}/statement-definitions/BalanceSheet");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    [Fact]
    public async Task Sales_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var party1 = Guid.CreateVersion7();
        // 1. In Active state: save customer profile succeeds
        var profile1Res = await fixture.PutAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/customer-profiles/{party1}", new
        {
            legalEntityId = fixture.EntityA,
            partyId = party1,
            customerPoRequired = false
        });
        Assert.Equal(HttpStatusCode.OK, profile1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_sales.sales_customer_profile where tenant_id = '{fixture.Tenant.Value}' and party_id = '{party1}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition Sales to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'sales';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload for party2: rejected with HTTP 403 module.lifecycle_readonly
        var party2 = Guid.CreateVersion7();
        var profile2Res = await fixture.PutAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/customer-profiles/{party2}", new
        {
            legalEntityId = fixture.EntityA,
            partyId = party2,
            customerPoRequired = true
        });
        Assert.Equal(HttpStatusCode.Forbidden, profile2Res.StatusCode);
        var errDoc = await profile2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Verify DB state unchanged
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_sales.sales_customer_profile where tenant_id = '{fixture.Tenant.Value}' and party_id = '{party2}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/sales/legal-entities/{fixture.EntityA}/orders");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    [Fact]
    public async Task Purchasing_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // 1. In Active state: save purchase settings succeeds
        var set1Res = await fixture.PutAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/settings", new
        {
            legalEntityId = fixture.EntityA,
            approvalRequired = true,
            approvalThreshold = 50000m,
            overReceiptPolicy = "Disallow",
            overReceiptTolerance = 0m,
            invoiceWithoutReceipt = false,
            threeWayMatching = true,
            buyerApproverSeparation = true,
            quantityTolerance = 0.05m,
            priceAbsoluteTolerance = 10m,
            pricePercentageTolerance = 0.02m,
            taxTolerance = 1m,
            invoiceEligibilityBasis = "Receipt"
        });
        Assert.Equal(HttpStatusCode.OK, set1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_purchasing.purchase_settings where tenant_id = '{fixture.Tenant.Value}' and legal_entity_id = '{fixture.EntityA}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition Purchasing to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'purchasing';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload: rejected with HTTP 403 module.lifecycle_readonly
        var set2Res = await fixture.PutAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/settings", new
        {
            legalEntityId = fixture.EntityA,
            approvalRequired = false,
            approvalThreshold = (decimal?)null,
            overReceiptPolicy = "Allow",
            overReceiptTolerance = 0m,
            invoiceWithoutReceipt = true,
            threeWayMatching = false,
            buyerApproverSeparation = false,
            quantityTolerance = 0m,
            priceAbsoluteTolerance = 0m,
            pricePercentageTolerance = 0m,
            taxTolerance = 0m,
            invoiceEligibilityBasis = "PO"
        });
        Assert.Equal(HttpStatusCode.Forbidden, set2Res.StatusCode);
        var errDoc = await set2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/settings");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
        var poReadRes = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders");
        Assert.Equal(HttpStatusCode.OK, poReadRes.StatusCode);
    }

    [Fact]
    public async Task Quality_ReadOnlyDisabledAndUnentitled_DenyRestrictedAuthenticatedMutation()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);
        var path = $"/api/v1/quality/dispositions?legalEntityId={fixture.EntityA:D}";
        var payload = new { decision = "Accept", reason = "Lifecycle security test", quantity = 1m };

        await fixture.ExecuteAdminSqlAsync($"update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'quality' and scope_type = 'legal_entity' and scope_id = '{fixture.EntityA}';");
        var readOnly = await fixture.PostAsync(client, path, payload);
        Assert.Equal(HttpStatusCode.Forbidden, readOnly.StatusCode);
        Assert.Equal("module.lifecycle_readonly", (await readOnly.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        await fixture.ExecuteAdminSqlAsync($"update platform.module_instance set status = 'Disabled' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'quality' and scope_type = 'legal_entity' and scope_id = '{fixture.EntityA}';");
        var disabled = await fixture.PostAsync(client, path, payload);
        Assert.Equal(HttpStatusCode.Forbidden, disabled.StatusCode);
        Assert.Equal("module.disabled", (await disabled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        await fixture.ExecuteAdminSqlAsync($"update platform.module_instance set status = 'Active' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'quality' and scope_type = 'legal_entity' and scope_id = '{fixture.EntityA}'; update platform.entitlement_snapshot set modules = modules - 'quality' where tenant_id = '{fixture.Tenant.Value}';");
        var unentitled = await fixture.PostAsync(client, path, payload);
        Assert.Equal(HttpStatusCode.Forbidden, unentitled.StatusCode);
        Assert.Equal("module.unentitled", (await unentitled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task POS_ActiveToReadOnly_BlocksMutationAndPreservesReads()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // 1. In Active state: create register succeeds
        var reg1Res = await fixture.PostAsync(client, "/api/v1/pos/registers", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "REG_SEC_01",
            name = "Security Register 1",
            currencyCode = "EGP",
            offlineEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, reg1Res.StatusCode);

        // Verify committed DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_register where tenant_id = '{fixture.Tenant.Value}' and code = 'REG_SEC_01'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 2. Transition POS to ReadOnly
        var setReadOnlySql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'pos';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setReadOnlySql);

        // 3. Exact same user, permission, and valid payload for REG_SEC_02: rejected with HTTP 403 module.lifecycle_readonly
        var reg2Res = await fixture.PostAsync(client, "/api/v1/pos/registers", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "REG_SEC_02",
            name = "Security Register 2",
            currencyCode = "EGP",
            offlineEnabled = false
        });
        Assert.Equal(HttpStatusCode.Forbidden, reg2Res.StatusCode);
        var errDoc = await reg2Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());

        // 4. Verify DB state unchanged
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_register where tenant_id = '{fixture.Tenant.Value}' and code = 'REG_SEC_02'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(0L, count);
        }

        // 5. Permitted historical reads succeed
        var readRes = await client.GetAsync($"/api/v1/pos/registers?legalEntityId={fixture.EntityA}");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
    }

    // -------------------------------------------------------------------------
    // SEPARATE NEGATIVE SECURITY CASES: RBAC, Entitlement, Scope, and Lifecycle
    // -------------------------------------------------------------------------

    [Fact]
    public async Task RBAC_UserLackingPermission_DeniedByAuthorizationNotLifecycle()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        // User does NOT have inventory.warehouse.manage on Entity B
        var res = await fixture.PostAsync(client, $"/api/v1/inventory/legal-entities/{fixture.EntityB}/warehouses", new
        {
            code = "WH_RBAC_TEST",
            name = "RBAC Test Warehouse",
            locationMode = "WarehouseOnly"
        });

        Assert.True(res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CommercialEntitlement_MissingEntitlement_FailsClosedWithModuleUnentitled()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();

        // Remove commercial entitlement for accounting
        var removeEntitlementSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            delete from platform.entitlement_snapshot where tenant_id = '{fixture.Tenant.Value}';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(removeEntitlementSql);

        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var doc = await (await client.GetAsync($"/api/v1/authorization/effective-access?legalEntityId={fixture.EntityA}")).Content.ReadFromJsonAsync<JsonElement>();
        var entitled = doc.GetProperty("entitledModules").EnumerateArray().Select(m => m.GetString()!).ToHashSet();
        Assert.DoesNotContain("accounting", entitled);

        var res = await fixture.PutAsync(client, $"/api/v1/accounting/legal-entities/{fixture.EntityA}/statement-definitions", new
        {
            code = "DEF_UNENTITLED",
            kind = "BalanceSheet",
            lines = new[]
            {
                new
                {
                    code = "L1",
                    nameAr = "الأصول",
                    nameEn = "Assets",
                    sequence = 1,
                    lineKind = "MappedAccounts",
                    accountType = "Asset"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var errDoc = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.unentitled", errDoc.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ModuleActivation_CommerciallyEntitledWithoutModuleInstance_FailsClosedWithModuleNotActivated()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();

        // Delete module instance for accounting, keeping commercial entitlement
        var deleteInstanceSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            delete from platform.module_instance where tenant_id = '{fixture.Tenant.Value}' and module_id = 'accounting';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(deleteInstanceSql);

        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var doc = await (await client.GetAsync($"/api/v1/authorization/effective-access?legalEntityId={fixture.EntityA}")).Content.ReadFromJsonAsync<JsonElement>();
        var status = doc.GetProperty("moduleStatuses").GetProperty("accounting").GetString();
        Assert.Equal("Disabled", status);

        var res = await fixture.PutAsync(client, $"/api/v1/accounting/legal-entities/{fixture.EntityA}/statement-definitions", new
        {
            code = "DEF_NOT_ACTIVATED",
            kind = "BalanceSheet",
            lines = new[]
            {
                new
                {
                    code = "L1",
                    nameAr = "الأصول",
                    nameEn = "Assets",
                    sequence = 1,
                    lineKind = "MappedAccounts",
                    accountType = "Asset"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var errDoc = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.not_activated", errDoc.GetProperty("code").GetString());
    }

    [Fact]
    public async Task FreshTenantModuleActivationReplaysAfterHostRestartAndHonorsEntitlementRevocation()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var inventoryInstanceId = await fixture.PrepareActivationAsync("inventory", includeDependencies: true);
        var posInstanceId = await fixture.PrepareActivationAsync("pos", includeDependencies: false);
        await fixture.GrantTenantPermissionAsync("platform.module.activate");
        await fixture.GrantTenantPermissionAsync("catalog.product.read");
        await fixture.GrantTenantPermissionAsync("catalog.product.create");
        await fixture.GrantTenantPermissionAsync("catalog.uom.manage");
        await fixture.GrantTenantPermissionAsync("catalog.product_uom.manage");
        await fixture.GrantTenantPermissionAsync("inventory.profile.manage");
        await fixture.GrantTenantPermissionAsync("ledger.configuration.manage");

        using var firstClient = fixture.CreateClient();
        await fixture.LoginAsync(firstClient);
        var mfa = fixture.GetRequiredService<MfaCredentialManager>();
        var enrollment = await mfa.EnrollAsync(fixture.IdentityId);
        await fixture.StepUpAsync(firstClient, enrollment.SecretBase32);

        const string activationKey = "fresh-inventory-activation-v1";
        var activationPath = $"/api/v1/tenants/{fixture.Tenant.Value:D}/modules/{inventoryInstanceId:D}/activate";
        var activatedResponse = await fixture.PostAsync(firstClient, activationPath, new { }, activationKey);
        Assert.Equal(HttpStatusCode.OK, activatedResponse.StatusCode);
        var activated = await activatedResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("AwaitingGoLive", activated.GetProperty("operationStatus").GetString());
        Assert.Equal("AwaitingGoLive", activated.GetProperty("moduleStatus").GetString());
        Assert.Equal(1, activated.GetProperty("attemptCount").GetInt32());

        var operationId = activated.GetProperty("operationId").GetGuid();
        var changedPayloadReplay = await fixture.PostAsync(firstClient, activationPath, new { changed = true }, activationKey);
        Assert.Equal(HttpStatusCode.Conflict, changedPayloadReplay.StatusCode);
        Assert.Equal("module.operation_idempotency_conflict", (await changedPayloadReplay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and id=$2 and status='AwaitingGoLive' and result_json is not null", fixture.Tenant.Value, operationId));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.audit_entry where tenant_id=$1 and correlation_id=$2 and action='activate'", fixture.Tenant.Value, operationId));

        fixture.RestartHost();
        using var restartedClient = fixture.CreateClient();
        await fixture.LoginWithMfaAsync(restartedClient, enrollment.SecretBase32);
        var replayResponse = await fixture.PostAsync(restartedClient, activationPath, new { }, activationKey);
        var replayBody = await replayResponse.Content.ReadAsStringAsync();
        Assert.True(replayResponse.StatusCode == HttpStatusCode.OK, $"Replay failed with {replayResponse.StatusCode}: {replayBody}");
        var replay = JsonSerializer.Deserialize<JsonElement>(replayBody);
        Assert.Equal(operationId, replay.GetProperty("operationId").GetGuid());
        Assert.Equal(1, replay.GetProperty("attemptCount").GetInt32());
        Assert.Equal("AwaitingGoLive", replay.GetProperty("moduleStatus").GetString());
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and idempotency_key=$2", fixture.Tenant.Value, activationKey));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.audit_entry where tenant_id=$1 and correlation_id=$2 and action='activate'", fixture.Tenant.Value, operationId));

        var goLiveResponse = await fixture.PostAsync(restartedClient,
            $"/api/v1/tenants/{fixture.Tenant.Value:D}/modules/{inventoryInstanceId:D}/go-live", new { }, "fresh-inventory-go-live-v1");
        Assert.Equal(HttpStatusCode.OK, goLiveResponse.StatusCode);
        var goLive = await goLiveResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", goLive.GetProperty("operationStatus").GetString());
        Assert.Equal("Active", goLive.GetProperty("moduleStatus").GetString());
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.audit_entry where tenant_id=$1 and correlation_id=$2 and action='go_live'", fixture.Tenant.Value, goLive.GetProperty("operationId").GetGuid()));

        var warehouseResponse = await fixture.PostAsync(restartedClient,
            $"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses",
            new { code = "ACTIVATED_INV", name = "Activated Inventory Warehouse", locationMode = "WarehouseOnly", branchId = fixture.BranchA1 });
        Assert.Equal(HttpStatusCode.Created, warehouseResponse.StatusCode);
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and code='ACTIVATED_INV'", fixture.Tenant.Value, fixture.EntityA));
        var warehouseId = Guid.Parse(await fixture.ScalarTextAsync("select id::text from business_inventory.warehouse where tenant_id=$1 and legal_entity_id=$2 and code='ACTIVATED_INV'", fixture.Tenant.Value, fixture.EntityA)
            ?? throw new InvalidOperationException("The created warehouse must have a persistent identifier."));
        var ledgerSetupResponse = await fixture.PostAsync(restartedClient,
            $"/api/v1/ledger/legal-entities/{fixture.EntityA:D}/managed-setup",
            new { templateCode = "development-core", mode = "Managed", fiscalYearStart = new DateOnly(DateTime.UtcNow.Year, 1, 1), fiscalYearEnd = new DateOnly(DateTime.UtcNow.Year, 12, 31) });
        Assert.Equal(HttpStatusCode.Created, ledgerSetupResponse.StatusCode);

        // Prove that a tenant without Development Seed data can create its own
        // Catalog identity and post an Inventory movement using a valid UOM snapshot.
        var baseUomResponse = await fixture.PostAsync(restartedClient, "/api/v1/catalog/uoms", new
        {
            code = "EA",
            nameAr = "وحدة",
            nameEn = "Each",
            dimension = "Count",
            allowFraction = false,
            precision = 0
        });
        Assert.Equal(HttpStatusCode.Created, baseUomResponse.StatusCode);
        var baseUom = await baseUomResponse.Content.ReadFromJsonAsync<JsonElement>();
        var baseUomId = baseUom.GetProperty("id").GetGuid();

        var productResponse = await fixture.PostAsync(restartedClient, "/api/v1/catalog/products", new
        {
            displayName = $"Fresh tenant inventory item {Guid.CreateVersion7():N}",
            nature = "Goods",
            sku = $"FT-{Guid.CreateVersion7():N}"[..18],
            nameAr = "صنف اختبار",
            nameEn = "Fresh tenant inventory item",
            categoryId = (Guid?)null,
            brandId = (Guid?)null,
            baseUomId
        });
        Assert.Equal(HttpStatusCode.Created, productResponse.StatusCode);
        var product = await productResponse.Content.ReadFromJsonAsync<JsonElement>();
        var productId = product.GetProperty("id").GetGuid();
        var variantId = product.GetProperty("defaultVariantId").GetGuid();

        var cartonUomResponse = await fixture.PostAsync(restartedClient, "/api/v1/catalog/uoms", new
        {
            code = $"CASE{Guid.CreateVersion7():N}"[..12],
            nameAr = "عبوة اختبار",
            nameEn = "Test case",
            dimension = "Count",
            allowFraction = false,
            precision = 0
        });
        Assert.Equal(HttpStatusCode.Created, cartonUomResponse.StatusCode);
        var cartonUom = await cartonUomResponse.Content.ReadFromJsonAsync<JsonElement>();
        var cartonUomId = cartonUom.GetProperty("id").GetGuid();
        var conversionResponse = await fixture.PostAsync(restartedClient,
            $"/api/v1/catalog/products/{productId:D}/variants/{variantId:D}/uoms",
            new { uomId = cartonUomId, factorToBase = 12m, effectiveFrom = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-1), TimeSpan.Zero), effectiveTo = (DateTimeOffset?)null });
        Assert.Equal(HttpStatusCode.Created, conversionResponse.StatusCode);

        var profileResponse = await fixture.PutAsync(restartedClient,
            $"/api/v1/inventory/legal-entities/{fixture.EntityA:D}/profiles/{variantId:D}",
            new
            {
                productVariantId = variantId,
                state = "StockTracked",
                tracking = "Quantity",
                valuation = "NonValuated",
                costing = (string?)null,
                negativeStock = "Disallow",
                defaultWarehouseId = warehouseId,
                reservationMode = "Disabled"
            });
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);

        var receiptKey = $"fresh-tenant-uom-receipt-{Guid.CreateVersion7():N}";
        var receiptResponse = await fixture.PostAsync(restartedClient,
            $"/api/v1/inventory/legal-entities/{fixture.EntityA:D}/receipts/confirm",
            new
            {
                productVariantId = variantId,
                warehouseId,
                locationId = (Guid?)null,
                enteredUomId = cartonUomId,
                enteredQuantity = 3m,
                operationalDate = DateOnly.FromDateTime(DateTime.UtcNow),
                postingDate = DateOnly.FromDateTime(DateTime.UtcNow),
                idempotencyKey = receiptKey,
                sourceModule = "inventory",
                sourceDocumentId = (Guid?)null
            });
        var receiptBody = await receiptResponse.Content.ReadAsStringAsync();
        Assert.True(receiptResponse.StatusCode == HttpStatusCode.Created, $"Fresh tenant UOM receipt failed with {receiptResponse.StatusCode}: {receiptBody}");
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_inventory.stock_movement_entry movement join business_inventory.inventory_operation operation on operation.tenant_id=movement.tenant_id and operation.id=movement.operation_id where movement.tenant_id=$1 and movement.legal_entity_id=$2 and movement.product_variant_id=$3 and operation.idempotency_key=$4 and movement.entered_quantity=3 and movement.conversion_factor_snapshot=12 and movement.base_quantity=36", fixture.Tenant.Value, fixture.EntityA, variantId, receiptKey));
        Assert.Equal(36m, await fixture.ScalarAsync("select sum(on_hand_base_quantity) from business_inventory.stock_balance where tenant_id=$1 and legal_entity_id=$2 and product_variant_id=$3", fixture.Tenant.Value, fixture.EntityA, variantId));

        var revokedModules = new[] { "banking", "crm", "accounting", "sales", "purchasing", "catalog", "pricing", "payments", "invoicing", "subledger", "tax", "quality" };
        await fixture.ReplaceEntitlementAsync(2, revokedModules);
        // Inventory is a non-purchasable foundation module, so entitlement revocation
        // must not incorrectly remove its already-active read surface.
        var inventoryReadAfterRevocation = await restartedClient.GetAsync($"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses");
        Assert.Equal(HttpStatusCode.OK, inventoryReadAfterRevocation.StatusCode);

        var deniedPosActivation = await fixture.PostAsync(restartedClient,
            $"/api/v1/tenants/{fixture.Tenant.Value:D}/modules/{posInstanceId:D}/activate", new { }, "revoked-pos-activation-v1");
        var deniedPosBody = await deniedPosActivation.Content.ReadAsStringAsync();
        Assert.True(deniedPosActivation.StatusCode == HttpStatusCode.Forbidden, $"Revoked activation returned {deniedPosActivation.StatusCode}: {deniedPosBody}");
        Assert.Equal("module.not_entitled", JsonSerializer.Deserialize<JsonElement>(deniedPosBody).GetProperty("code").GetString());
        Assert.Equal("Requested", await fixture.ScalarTextAsync("select status from platform.module_instance where tenant_id=$1 and id=$2", fixture.Tenant.Value, posInstanceId));
        Assert.Equal(0L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and idempotency_key='revoked-pos-activation-v1'", fixture.Tenant.Value));
    }

    [Fact]
    public async Task F0_ConcurrentActivationWorkersHaveOneDurableWinner()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var instanceId = await fixture.PrepareActivationAsync("quality", includeDependencies: true);
        await fixture.GrantTenantPermissionAsync("platform.module.activate");

        using var firstClient = fixture.CreateClient();
        using var secondClient = fixture.CreateClient();
        await fixture.LoginAsync(firstClient);
        var mfa = fixture.GetRequiredService<MfaCredentialManager>();
        var enrollment = await mfa.EnrollAsync(fixture.IdentityId);
        await fixture.LoginWithMfaAsync(secondClient, enrollment.SecretBase32);
        await fixture.StepUpAsync(firstClient, enrollment.SecretBase32);

        var path = $"/api/v1/tenants/{fixture.Tenant.Value:D}/modules/{instanceId:D}/activate";
        var responses = await Task.WhenAll(
            fixture.PostAsync(firstClient, path, new { mode = "concurrent" }, "f0-concurrent-quality-v1"),
            fixture.PostAsync(secondClient, path, new { mode = "concurrent" }, "f0-concurrent-quality-v1"));

        Assert.All(responses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and idempotency_key=$2", fixture.Tenant.Value, "f0-concurrent-quality-v1"));
        Assert.Equal(1L, await fixture.ScalarAsync("select attempt_count from platform.module_operation where tenant_id=$1 and idempotency_key=$2", fixture.Tenant.Value, "f0-concurrent-quality-v1"));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.audit_entry where tenant_id=$1 and action='activate' and metadata_json->>'operationId' is not null and correlation_id = (select id from platform.module_operation where tenant_id=$1 and idempotency_key=$2)", fixture.Tenant.Value, "f0-concurrent-quality-v1"));
    }

    [Fact]
    public async Task F0_EntitlementRevocationBeforeActivationCompletionRejectsCompletion()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var instanceId = await fixture.PrepareActivationAsync("quality", includeDependencies: true);
        await fixture.GrantTenantPermissionAsync("platform.module.activate");

        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);
        var mfa = fixture.GetRequiredService<MfaCredentialManager>();
        var enrollment = await mfa.EnrollAsync(fixture.IdentityId);
        await fixture.StepUpAsync(client, enrollment.SecretBase32);

        var activation = await fixture.PostAsync(client,
            $"/api/v1/tenants/{fixture.Tenant.Value:D}/modules/{instanceId:D}/activate",
            new { mode = "revocation-race" }, "f0-revocation-race-v1");
        Assert.Equal(HttpStatusCode.OK, activation.StatusCode);
        Assert.Equal("AwaitingGoLive", (await activation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("moduleStatus").GetString());

        await fixture.ReplaceEntitlementAsync(2, ["banking", "crm", "inventory", "accounting", "sales", "purchasing", "pos", "catalog", "pricing", "payments", "invoicing", "subledger", "tax"]);

        var response = await fixture.PostAsync(client,
            $"/api/v1/tenants/{fixture.Tenant.Value:D}/modules/{instanceId:D}/go-live",
            new { mode = "revocation-race" }, "f0-revocation-go-live-v1");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("module.go_live_not_entitled", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal("AwaitingGoLive", await fixture.ScalarTextAsync("select status from platform.module_instance where tenant_id=$1 and id=$2", fixture.Tenant.Value, instanceId));
        Assert.Equal(0L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and idempotency_key=$2", fixture.Tenant.Value, "f0-revocation-go-live-v1"));
    }

    [Fact]
    public async Task F0_RevocationDuringActivationRejectsFinalPersistence()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var instanceId = await fixture.PrepareActivationAsync("quality", includeDependencies: true);
        var registry = fixture.GetRequiredService<IModuleRegistry>();
        Assert.True(registry.Find("quality").Purchasable);
        Assert.True(registry.Find("quality").Lifecycle.SupportsGoLive);
        var contributor = new PausingActivationContributor();
        var commands = new NpgsqlModuleLifecycleCommandService(
            fixture.GetRequiredService<NpgsqlDataSource>(), new ModuleLifecycleService(registry, [contributor]), registry,
            fixture.GetRequiredService<IEntitlementSnapshotStore>(), fixture.GetRequiredService<IEntitlementVerifier>());
        const string key = "f0-during-activation-revocation-v1";
        var activation = commands.ActivateAsync(fixture.Tenant, instanceId, fixture.IdentityId.Value, fixture.MembershipId.Value, key);
        try
        {
            await contributor.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal("Provisioning", await fixture.ScalarTextAsync("select status from platform.module_instance where tenant_id=$1 and id=$2", fixture.Tenant.Value, instanceId));
            Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and idempotency_key=$2 and status='Running' and expected_entitlement_version=1 and result_json is null", fixture.Tenant.Value, key));
            await fixture.ReplaceEntitlementAsync(2, ["banking", "crm", "inventory", "accounting", "sales", "purchasing", "pos", "catalog", "pricing", "payments", "invoicing", "subledger", "tax"]);
            Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.entitlement_snapshot where tenant_id=$1 and snapshot_version=2 and not (modules ? 'quality')", fixture.Tenant.Value));
        }
        finally { contributor.Release.TrySetResult(); }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await activation);
        Assert.Equal("module.entitlement_changed_during_activation", error.Message);
        Assert.Equal("Failed", await fixture.ScalarTextAsync("select status from platform.module_instance where tenant_id=$1 and id=$2", fixture.Tenant.Value, instanceId));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and idempotency_key=$2 and status='Failed' and error_code='module.entitlement_changed_during_activation' and result_json is null", fixture.Tenant.Value, key));
        Assert.Equal(0L, await fixture.ScalarAsync("select count(*) from platform.audit_entry where tenant_id=$1 and action='activate' and correlation_id=(select id from platform.module_operation where tenant_id=$1 and idempotency_key=$2)", fixture.Tenant.Value, key));
    }

    [Fact]
    public async Task IndustryProfileAvailabilityFailsClosedWithoutSectorEntitlement()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        await fixture.ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status='ReadOnly',version=version+1
            where tenant_id='{fixture.Tenant.Value}' and module_id='inventory' and scope_type='legal_entity' and scope_id='{fixture.EntityA}';
            insert into platform.role_permission(tenant_id,role_id,permission_code)
            select '{fixture.Tenant.Value}',id,'platform.settings.read' from platform.role
            where tenant_id='{fixture.Tenant.Value}' and code='operator-a' on conflict do nothing;
            insert into platform.role_permission(tenant_id,role_id,permission_code)
            select '{fixture.Tenant.Value}',id,'platform.settings.manage' from platform.role
            where tenant_id='{fixture.Tenant.Value}' and code='operator-a' on conflict do nothing;
            reset app.tenant_id;
            reset role;
            """);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var beforeSelection = await fixture.ScalarAsync("select count(*) from platform.industry_profile_selection where tenant_id=$1", fixture.Tenant.Value);
        var beforeOperations = await fixture.ScalarAsync("select count(*) from platform.industry_profile_apply where tenant_id=$1", fixture.Tenant.Value);
        var beforePermissions = await fixture.ScalarAsync("select count(*) from platform.role_permission where tenant_id=$1", fixture.Tenant.Value);
        var availableResponse = await client.GetAsync($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/available");
        Assert.Equal(HttpStatusCode.OK, availableResponse.StatusCode);
        var available = await availableResponse.Content.ReadFromJsonAsync<JsonElement[]>();
        Assert.Empty(available!);
        await fixture.ReplaceEntitlementAsync(2, ["construction"]);
        var constructionOnly = await client.GetFromJsonAsync<JsonElement[]>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/available");
        Assert.Equal(["construction"], constructionOnly!.Select(item => item.GetProperty("id").GetString() ?? throw new InvalidOperationException("An available profile must include its stable ID.")).ToArray());
        await fixture.ReplaceEntitlementAsync(3, ["real-estate-development"]);
        var realEstateOnly = await client.GetFromJsonAsync<JsonElement[]>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/available");
        Assert.Equal(["real-estate-development"], realEstateOnly!.Select(item => item.GetProperty("id").GetString() ?? throw new InvalidOperationException("An available profile must include its stable ID.")).ToArray());
        await fixture.ReplaceEntitlementAsync(4, ["construction", "real-estate-development"]);
        var dualEntitlement = await client.GetFromJsonAsync<JsonElement[]>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/available");
        Assert.Equal(2, dualEntitlement!.Length);
        Assert.Equal(["construction", "real-estate-development"], dualEntitlement.Select(item => item.GetProperty("id").GetString() ?? throw new InvalidOperationException("An available profile must include its stable ID.")).Order(StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain("mixed", dualEntitlement.Select(item => item.GetProperty("id").GetString()));
        await fixture.ReplaceEntitlementAsync(5, ["inventory", "accounting", "sales", "purchasing", "pos", "catalog", "pricing", "payments", "invoicing", "subledger", "tax", "banking", "crm"]);
        var unscopedDefinitions = await client.GetAsync("/api/v1/platform/industry-profiles");
        Assert.Equal(HttpStatusCode.NotFound, unscopedDefinitions.StatusCode);
        var previewResponse = await client.GetAsync($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/preview/construction");
        Assert.Equal(HttpStatusCode.NotFound, previewResponse.StatusCode);
        var confirmResponse = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", new
        {
            profileId = "construction",
            previewFingerprint = "unavailable-without-entitlement",
            idempotencyKey = "industry-profile-blocked-preview-v1"
        }, "industry-profile-blocked-preview-v1");
        Assert.Equal(HttpStatusCode.NotFound, confirmResponse.StatusCode);

        var otherEntityResponse = await client.GetAsync($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityB}/preview/construction");
        Assert.Equal(HttpStatusCode.Forbidden, otherEntityResponse.StatusCode);
        var otherEntityAvailability = await client.GetAsync($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityB}/available");
        Assert.Equal(HttpStatusCode.Forbidden, otherEntityAvailability.StatusCode);
        Assert.Equal(beforeSelection, await fixture.ScalarAsync("select count(*) from platform.industry_profile_selection where tenant_id=$1", fixture.Tenant.Value));
        Assert.Equal(beforeOperations, await fixture.ScalarAsync("select count(*) from platform.industry_profile_apply where tenant_id=$1", fixture.Tenant.Value));
        Assert.Equal(beforePermissions, await fixture.ScalarAsync("select count(*) from platform.role_permission where tenant_id=$1", fixture.Tenant.Value));
        Assert.Equal(0L, await fixture.ScalarAsync("select count(*) from platform.role_permission where tenant_id=$1 and permission_code like 'industry.%'", fixture.Tenant.Value));
    }

    [Fact]
    public async Task EntitledIndustryProfilesApplyIdempotentlyAndPersistOwnerRecords()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var registry = fixture.GetRequiredService<IModuleRegistry>();
        var moduleIds = new HashSet<string>(StringComparer.Ordinal);
        void AddClosure(string moduleId)
        {
            if (!moduleIds.Add(moduleId)) return;
            foreach (var dependency in registry.GetHardDependencies(moduleId)) AddClosure(dependency);
        }
        AddClosure("construction");
        AddClosure("real-estate-development");
        var entitled = moduleIds.Where(id => registry.Find(id).Purchasable).Order(StringComparer.Ordinal).ToArray();
        await fixture.ReplaceEntitlementAsync(2, entitled);

        var values = string.Join(",\n", moduleIds.Order(StringComparer.Ordinal).Select(id => $"('{fixture.Tenant.Value}'::uuid,'{id}')"));
        var permissions = new[] { "platform.settings.read", "platform.settings.manage", "construction.site.read", "construction.site.create", "realestate.development.read", "realestate.development.create", "projects.read" };
        var permissionValues = string.Join(",\n", permissions.Select(permission => $"('{fixture.Tenant.Value}'::uuid,'{permission}')"));
        var projectId = Guid.CreateVersion7();
        await fixture.ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            set app.legal_entity_id = '{fixture.EntityA}';
            update platform.module_instance set status='Active',version=version+1
              where tenant_id='{fixture.Tenant.Value}' and module_id = any(array[{string.Join(',', moduleIds.Order(StringComparer.Ordinal).Select(id => $"'{id}'"))}])
                and (scope_type='tenant' or (scope_type='legal_entity' and scope_id='{fixture.EntityA}'));
            insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version)
              select gen_random_uuid(),v.tenant_id,v.module_id,'tenant',null,'Active','1.0.0',1
              from (values {values}) as v(tenant_id,module_id)
              where not exists(select 1 from platform.module_instance i where i.tenant_id=v.tenant_id and i.module_id=v.module_id and i.scope_type='tenant');
            insert into platform.role_permission(tenant_id,role_id,permission_code)
              select p.tenant_id,r.id,p.permission_code from (values {permissionValues}) as p(tenant_id,permission_code)
              join platform.role r on r.tenant_id=p.tenant_id and r.code='operator-a'
              on conflict do nothing;
            reset app.legal_entity_id;
            reset app.tenant_id;
            reset role;
            """);
        await fixture.ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            set app.legal_entity_id = '{fixture.EntityA}';
            insert into business_projects.project(tenant_id,id,legal_entity_id,project_number,name,project_type,start_date,lifecycle_state,execution_health,billing_model,created_by)
              values('{fixture.Tenant.Value}','{projectId}','{fixture.EntityA}','W1-{projectId.ToString("N")[..8]}','W1 Construction Reference','InternalProject',current_date,'Active','NotAssessed','NonBillable','{fixture.IdentityId.Value}');
            reset app.legal_entity_id;
            reset app.tenant_id;
            reset role;
            """);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);
        var constructionPreview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/preview/construction");
        Assert.True(constructionPreview.GetProperty("canConfirm").GetBoolean());
        const string constructionKey = "w1-owner-construction-setup-v1";
        var constructionBody = new
        {
            profileId = "construction",
            previewFingerprint = constructionPreview.GetProperty("fingerprint").GetString(),
            idempotencyKey = constructionKey,
            configuration = new { projectId, siteCode = "W1-SITE", displayName = "W1 Construction Site" }
        };
        var constructionApply = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", constructionBody, constructionKey);
        Assert.Contains(constructionApply.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Accepted });
        JsonElement result;
        if (constructionApply.StatusCode == HttpStatusCode.Accepted)
        {
            var pendingOperationId = Guid.Parse(await fixture.ScalarTextAsync("select operation_id::text from platform.industry_profile_apply where tenant_id=$1 and legal_entity_id=$2 and request_key=$3", fixture.Tenant.Value, fixture.EntityA, constructionKey)
                ?? throw new InvalidOperationException("The pending construction apply operation was not persisted."));
            var recoveredApply = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/operations/{pendingOperationId}/resume", new { }, "w1-owner-construction-recovery-v1");
            Assert.Equal(HttpStatusCode.OK, recoveredApply.StatusCode);
            result = (await recoveredApply.Content.ReadFromJsonAsync<JsonElement>()).Clone();
        }
        else result = (await constructionApply.Content.ReadFromJsonAsync<JsonElement>()).Clone();
        Assert.Equal("Succeeded", result.GetProperty("state").GetString());
        Assert.Equal("Draft", result.GetProperty("ownerState").GetString());
        var constructionOperationId = result.GetProperty("operationId").GetGuid();
        var replay = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", constructionBody, constructionKey);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and site_code='W1-SITE'", fixture.Tenant.Value, fixture.EntityA));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_construction.construction_site_operation where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3", fixture.Tenant.Value, fixture.EntityA, constructionKey));

        var conflictBody = new { profileId = "construction", previewFingerprint = constructionPreview.GetProperty("fingerprint").GetString(), idempotencyKey = constructionKey, configuration = new { projectId, siteCode = "W1-SITE", displayName = "Different Payload" } };
        var conflict = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", conflictBody, constructionKey);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        await fixture.ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            delete from platform.industry_profile_selection where tenant_id='{fixture.Tenant.Value}' and legal_entity_id='{fixture.EntityA}' and profile_id='construction';
            update platform.industry_profile_apply set state='Unknown',lease_until=null,expected_preview_fingerprint='{constructionPreview.GetProperty("fingerprint").GetString()}'
              where tenant_id='{fixture.Tenant.Value}' and legal_entity_id='{fixture.EntityA}' and operation_id='{constructionOperationId}';
            update platform.industry_profile_apply_step set status='Unknown',lease_until=null
              where tenant_id='{fixture.Tenant.Value}' and legal_entity_id='{fixture.EntityA}' and operation_id='{constructionOperationId}' and step_code='owner-setup';
            reset app.tenant_id;
            reset role;
            """);
        var resumed = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/operations/{constructionOperationId}/resume", new { }, "w1-owner-recovery-v1");
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.Equal("Succeeded", (await resumed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString());
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and site_code='W1-SITE'", fixture.Tenant.Value, fixture.EntityA));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_construction.construction_site_operation where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3", fixture.Tenant.Value, fixture.EntityA, constructionOperationId));

        var upgradePreview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/preview/construction");
        const string constructionUpgradeKey = "w1-owner-construction-upgrade-v1";
        var constructionUpgrade = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", new
        {
            profileId = "construction",
            previewFingerprint = upgradePreview.GetProperty("fingerprint").GetString(),
            idempotencyKey = constructionUpgradeKey,
            mode = "Upgrade",
            configuration = new { projectId, siteCode = "W1-SITE", displayName = "W1 Construction Site" }
        }, constructionUpgradeKey);
        Assert.Equal(HttpStatusCode.OK, constructionUpgrade.StatusCode);
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and site_code='W1-SITE'", fixture.Tenant.Value, fixture.EntityA));

        var handoverSiteId=Guid.Parse(await fixture.ScalarTextAsync("select id::text from business_construction.construction_site where tenant_id=$1 and legal_entity_id=$2 and site_code='W1-SITE'",fixture.Tenant.Value,fixture.EntityA)
            ?? throw new InvalidOperationException("Construction site was not created."));
        using var siteRead=await client.GetAsync($"/api/v1/construction/legal-entities/{fixture.EntityA}/sites/{handoverSiteId}");
        Assert.Equal(HttpStatusCode.OK,siteRead.StatusCode);
        var siteBeforeHandover=await siteRead.Content.ReadFromJsonAsync<JsonElement>();
        var actualHandoverDate=DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var unverifiedEvidence=await fixture.PostAsync(client,$"/api/v1/construction/legal-entities/{fixture.EntityA}/sites/{handoverSiteId}/actions/complete",new
        {
            version=siteBeforeHandover.GetProperty("version").GetInt64(),
            details=new { handedOverOn=actualHandoverDate,workScope="Completed office fit-out",recipient="Facilities manager",
                unresolvedItems=Array.Empty<string>(),outstandingContractualObligations=Array.Empty<string>(),evidenceFileRefs=new[]{Guid.CreateVersion7()} }
        },"w3-site-handover-unverified-evidence-v1");
        Assert.Equal(HttpStatusCode.BadRequest,unverifiedEvidence.StatusCode);
        Assert.Equal(0L,await fixture.ScalarAsync("select count(*) from business_construction.construction_site_handover_revision where tenant_id=$1 and legal_entity_id=$2 and site_id=$3",fixture.Tenant.Value,fixture.EntityA,handoverSiteId));
        const string handoverKey="w3-site-handover-v1";
        var handover=await fixture.PostAsync(client,$"/api/v1/construction/legal-entities/{fixture.EntityA}/sites/{handoverSiteId}/actions/complete",new
        {
            version=siteBeforeHandover.GetProperty("version").GetInt64(),
            details=new { handedOverOn=actualHandoverDate,workScope="Completed office fit-out",recipient="Facilities manager",
                unresolvedItems=HandoverUnresolvedItems,outstandingContractualObligations=HandoverObligations,evidenceFileRefs=Array.Empty<Guid>() }
        },handoverKey);
        Assert.Equal(HttpStatusCode.OK,handover.StatusCode);
        var handedOver=await handover.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed",handedOver.GetProperty("state").GetString());
        var handoverDetails=handedOver.GetProperty("handover");
        Assert.Equal(actualHandoverDate,handoverDetails.GetProperty("handedOverOn").GetString());
        Assert.Equal("Completed office fit-out",handoverDetails.GetProperty("workScope").GetString());
        Assert.Equal("Facilities manager",handoverDetails.GetProperty("recipient").GetString());
        Assert.Equal("Retainage release remains pending",handoverDetails.GetProperty("outstandingContractualObligations")[0].GetString());
        Assert.Equal(1L,await fixture.ScalarAsync("select count(*) from business_construction.construction_site_handover_revision where tenant_id=$1 and legal_entity_id=$2 and site_id=$3",fixture.Tenant.Value,fixture.EntityA,handoverSiteId));

        const string handoverCorrectionKey="w3-site-handover-correction-v1";
        var correctedHandover=await fixture.PostAsync(client,$"/api/v1/construction/legal-entities/{fixture.EntityA}/sites/{handoverSiteId}/actions/correct-handover",new
        {
            version=handedOver.GetProperty("version").GetInt64(),reason="Recipient confirmed the full handover area.",
            details=new { handedOverOn=actualHandoverDate,workScope="Completed office and reception fit-out",recipient="Facilities manager",
                unresolvedItems=HandoverUnresolvedItems,outstandingContractualObligations=HandoverObligations,evidenceFileRefs=Array.Empty<Guid>() }
        },handoverCorrectionKey);
        Assert.Equal(HttpStatusCode.OK,correctedHandover.StatusCode);
        var correctedHandoverBody=await correctedHandover.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2,correctedHandoverBody.GetProperty("handover").GetProperty("revision").GetInt32());
        Assert.Equal("Recipient confirmed the full handover area.",correctedHandoverBody.GetProperty("handover").GetProperty("correctionReason").GetString());
        Assert.Equal(2L,await fixture.ScalarAsync("select count(*) from business_construction.construction_site_handover_revision where tenant_id=$1 and legal_entity_id=$2 and site_id=$3",fixture.Tenant.Value,fixture.EntityA,handoverSiteId));
        Assert.Equal("Completed office fit-out",await fixture.ScalarTextAsync("select work_scope from business_construction.construction_site_handover_revision where tenant_id=$1 and legal_entity_id=$2 and site_id=$3 and revision=1",fixture.Tenant.Value,fixture.EntityA,handoverSiteId));

        var realEstatePreview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/preview/real-estate-development");
        Assert.True(realEstatePreview.GetProperty("canConfirm").GetBoolean());
        const string realEstateKey = "w1-owner-real-estate-setup-v1";
        var realEstateBody = new
        {
            profileId = "real-estate-development",
            previewFingerprint = realEstatePreview.GetProperty("fingerprint").GetString(),
            idempotencyKey = realEstateKey,
            configuration = new { developmentCode = "W1-DEV", displayName = "W1 Development Identity" }
        };
        var realEstateResponses = await Task.WhenAll(
            fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", realEstateBody, realEstateKey),
            fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", realEstateBody, realEstateKey));
        Assert.All(realEstateResponses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Accepted }));
        var realEstateOperation = Guid.Parse(await fixture.ScalarTextAsync("select operation_id::text from platform.industry_profile_apply where tenant_id=$1 and legal_entity_id=$2 and request_key=$3", fixture.Tenant.Value, fixture.EntityA, realEstateKey)
            ?? throw new InvalidOperationException("The concurrent industry apply operation was not persisted."));
        var realEstateOperationState = await fixture.ScalarTextAsync("select state from platform.industry_profile_apply where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3", fixture.Tenant.Value, fixture.EntityA, realEstateOperation);
        if (realEstateOperationState != "Succeeded")
        {
            var recovered = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/operations/{realEstateOperation}/resume", new { }, "w1-owner-real-estate-recovery-v1");
            Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
            Assert.Equal("Succeeded", (await recovered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString());
        }
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_real_estate.development_identity where tenant_id=$1 and legal_entity_id=$2 and development_code='W1-DEV' and state='Draft'", fixture.Tenant.Value, fixture.EntityA));
        Assert.Equal(2L, await fixture.ScalarAsync("select count(*) from platform.industry_profile_selection where tenant_id=$1 and legal_entity_id=$2 and selection_state='Selected'", fixture.Tenant.Value, fixture.EntityA));
        var removePreview = await client.GetFromJsonAsync<JsonElement>($"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/preview/real-estate-development");
        const string removeKey = "w1-owner-real-estate-remove-v1";
        var remove = await fixture.PostAsync(client, $"/api/v1/platform/industry-profiles/legal-entities/{fixture.EntityA}/confirm", new
        {
            profileId = "real-estate-development",
            previewFingerprint = removePreview.GetProperty("fingerprint").GetString(),
            idempotencyKey = removeKey,
            mode = "RemoveSelection",
            configuration = new { }
        }, removeKey);
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.industry_profile_selection where tenant_id=$1 and legal_entity_id=$2 and profile_id='real-estate-development' and selection_state='Removed' and removed_at is not null", fixture.Tenant.Value, fixture.EntityA));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from business_real_estate.development_identity where tenant_id=$1 and legal_entity_id=$2 and development_code='W1-DEV'", fixture.Tenant.Value, fixture.EntityA));
    }

    private sealed class PausingActivationContributor : IRecoverableModuleLifecycleContributor
    {
        public string ModuleId => "quality";
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task ValidateActivationAsync(ModuleInstance instance, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ProvisionAsync(ModuleInstance instance, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ValidateActivationAsync(ModuleInstance instance, ModuleLifecycleOperationContext operation, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public async Task ProvisionAsync(ModuleInstance instance, ModuleLifecycleOperationContext operation, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }
        public Task PrepareGoLiveAsync(ModuleInstance instance, ModuleLifecycleOperationContext operation, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task F0_StaleLeaseCannotFinalizeAfterLeaseEpochChanges()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var instanceId = await fixture.PrepareActivationAsync("quality", includeDependencies: true);
        var operationId = Guid.CreateVersion7();
        await fixture.ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            insert into platform.module_operation(id,tenant_id,module_instance_id,operation_type,status,requested_by,idempotency_key,started_at,operation_step,attempt_count,updated_at,request_hash,expected_entitlement_version,lease_epoch,lease_until)
            values('{operationId}','{fixture.Tenant.Value}','{instanceId}','activate','Running','{fixture.IdentityId.Value}','f0-stale-lease-v1',now(),'provisioning',1,now(),'stale-proof',1,1,now()+interval '5 minutes');
            update platform.module_operation set lease_epoch=2 where tenant_id='{fixture.Tenant.Value}' and id='{operationId}';
            reset app.tenant_id;
            reset role;
            """);

        var staleProgress = await fixture.ScalarAsync("""
            update platform.module_instance set status='Provisioning'
            where tenant_id=$1 and id=$2 and exists (
                select 1 from platform.module_operation where tenant_id=$1 and id=$3 and lease_epoch=$4 and status='Running'
            )
            returning 1
            """, fixture.Tenant.Value, instanceId, operationId, 1L);
        Assert.Equal(0L, staleProgress);

        var staleOutcome = await fixture.ScalarAsync("""
            update platform.module_operation set status='Completed', lease_until=null
            where tenant_id=$1 and id=$2 and lease_epoch=$3 and status='Running'
            returning 1
            """, fixture.Tenant.Value, operationId, 1L);
        Assert.Equal(0L, staleOutcome);
        Assert.Equal("Running", await fixture.ScalarTextAsync("select status from platform.module_operation where tenant_id=$1 and id=$2", fixture.Tenant.Value, operationId));
        Assert.Equal("Requested", await fixture.ScalarTextAsync("select status from platform.module_instance where tenant_id=$1 and id=$2", fixture.Tenant.Value, instanceId));
    }

    [Fact]
    public async Task F0_ForwardMigrationsRejectInvalidExistingScopeRowsAndPreserveValidOperations()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var targetInstanceId = await fixture.PrepareActivationAsync("quality", includeDependencies: true);
        var duplicateA = Guid.CreateVersion7();
        var duplicateB = Guid.CreateVersion7();
        var invalidTenant = Guid.CreateVersion7();
        var invalidEntity = Guid.CreateVersion7();
        var oldOperationId = Guid.CreateVersion7();
        var scopeMigration = Path.Combine(FindRepositoryRoot(), "backend", "DbMigrator", "Database", "bootstrap", "platform-kernel-forward-fix-module-instance-scope-identity.sql");
        var recoveryMigration = Path.Combine(FindRepositoryRoot(), "backend", "DbMigrator", "Database", "bootstrap", "platform-kernel-forward-fix-module-operation-recovery.sql");

        await fixture.ExecuteAdminSqlAsync("""
            drop index if exists platform.ux_module_instance_tenant_identity;
            drop index if exists platform.ux_module_instance_legal_entity_identity;
            alter table platform.module_instance drop constraint if exists module_instance_scope_identity_check;
            alter table platform.module_operation drop constraint if exists module_operation_lease_epoch_check;
            alter table platform.module_operation drop constraint if exists module_operation_attempt_count_check;
            alter table platform.module_operation drop column if exists lease_epoch;
            alter table platform.module_operation drop column if exists request_hash;
            alter table platform.module_operation drop column if exists expected_entitlement_version;
            """);

        await fixture.ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version)
            values
                ('{duplicateA}','{fixture.Tenant.Value}','f0-migration-duplicate','tenant',null,'Requested','1.0.0',1),
                ('{duplicateB}','{fixture.Tenant.Value}','f0-migration-duplicate','tenant',null,'Requested','1.0.0',1),
                ('{invalidTenant}','{fixture.Tenant.Value}','f0-migration-invalid','tenant','{fixture.EntityA}','Requested','1.0.0',1),
                ('{invalidEntity}','{fixture.Tenant.Value}','f0-migration-invalid-entity','legal_entity',null,'Requested','1.0.0',1);
            insert into platform.module_operation(id,tenant_id,module_instance_id,operation_type,status,requested_by,idempotency_key,started_at)
            values('{oldOperationId}','{fixture.Tenant.Value}','{targetInstanceId}','activate','Requested','{fixture.IdentityId.Value}','f0-old-operation-v1',now());
            reset app.tenant_id;
            reset role;
            """);

        var duplicateFailure = await Assert.ThrowsAsync<PostgresException>(() => fixture.ExecuteAdminSqlFileAsync(scopeMigration));
        Assert.Contains("platform.module_instance_scope_identity_conflict", duplicateFailure.MessageText, StringComparison.Ordinal);
        await fixture.ExecuteAdminSqlAsync($"delete from platform.module_instance where tenant_id='{fixture.Tenant.Value}' and id in ('{duplicateA}','{duplicateB}');");

        var invalidFailure = await Assert.ThrowsAsync<PostgresException>(() => fixture.ExecuteAdminSqlFileAsync(scopeMigration));
        Assert.Contains("platform.module_instance_scope_identity_invalid", invalidFailure.MessageText, StringComparison.Ordinal);
        await fixture.ExecuteAdminSqlAsync($"delete from platform.module_instance where tenant_id='{fixture.Tenant.Value}' and id in ('{invalidTenant}','{invalidEntity}');");

        await fixture.ExecuteAdminSqlFileAsync(scopeMigration);
        await fixture.ExecuteAdminSqlFileAsync(recoveryMigration);
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from platform.module_operation where tenant_id=$1 and id=$2 and idempotency_key=$3 and attempt_count=0 and lease_epoch=0 and request_hash=''", fixture.Tenant.Value, oldOperationId, "f0-old-operation-v1"));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from pg_constraint where conrelid='platform.module_instance'::regclass and conname='module_instance_scope_identity_check'"));
        Assert.Equal(1L, await fixture.ScalarAsync("select count(*) from pg_constraint where conrelid='platform.module_operation'::regclass and conname='module_operation_lease_epoch_check'"));
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "backend", "DbMigrator", "DbMigrator.csproj"))) return current.FullName;
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("Repository root was not found from the integration test output directory.");
    }

    private static string Totp(string secretBase32, DateTimeOffset now)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var secret = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in secretBase32)
        {
            var value = alphabet.IndexOf(character);
            if (value < 0) throw new FormatException("Invalid test MFA secret.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8) { secret.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
        }

        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(counter, (ulong)(now.ToUnixTimeSeconds() / 30));
#pragma warning disable CA5350
        using var hmac = new HMACSHA1(secret.ToArray());
#pragma warning restore CA5350
        var hash = hmac.ComputeHash(counter.ToArray());
        var offset = hash[^1] & 0x0f;
        var code = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (code % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Scope_ScopeConflict_FailsClosedWithScopeConflict()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        var csrf = await csrfResponse.Content.ReadFromJsonAsync<CsrfResponse>();

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses")
        {
            Content = JsonContent.Create(new
            {
                code = "WH_CONFLICT",
                name = "Conflict Test",
                locationMode = "WarehouseOnly"
            })
        };
        request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        request.Headers.Add("X-Legal-Entity-Id", fixture.EntityB.ToString("D"));

        var res = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var errDoc = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("scope.conflict", errDoc.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Scope_LegalEntityInstanceOverride_TakesPrecedenceOverTenantScope()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();

        var overrideSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'Active'
            where tenant_id = '{fixture.Tenant.Value}' and module_id = 'inventory' and scope_type = 'tenant' and scope_id is null;
            update platform.module_instance set status = 'ReadOnly' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'inventory' and scope_type = 'legal_entity' and scope_id = '{fixture.EntityA}';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(overrideSql);

        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var res = await client.GetAsync($"/api/v1/authorization/effective-access?legalEntityId={fixture.EntityA}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var doc = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ReadOnly", doc.GetProperty("moduleStatuses").GetProperty("inventory").GetString());

        var mutateRes = await fixture.PostAsync(client, $"/api/v1/inventory/legal-entities/{fixture.EntityA}/warehouses", new
        {
            code = "WH_OVERRIDE",
            name = "Override Warehouse",
            locationMode = "WarehouseOnly"
        });
        Assert.Equal(HttpStatusCode.Forbidden, mutateRes.StatusCode);
        var errDoc = await mutateRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.lifecycle_readonly", errDoc.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Scope_CrossTenantAndCrossBranch_Denied()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var resA1 = await client.GetAsync($"/api/v1/authorization/effective-access?legalEntityId={fixture.EntityA}&branchId={fixture.BranchA1}");
        Assert.Equal(HttpStatusCode.OK, resA1.StatusCode);
        var docA1 = await resA1.Content.ReadFromJsonAsync<JsonElement>();
        var permsA1 = docA1.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).ToHashSet();
        Assert.Contains("inventory.stock.read", permsA1);

        var resA2 = await client.GetAsync($"/api/v1/authorization/effective-access?legalEntityId={fixture.EntityA}&branchId={fixture.BranchA2}");
        Assert.Equal(HttpStatusCode.OK, resA2.StatusCode);
        var docA2 = await resA2.Content.ReadFromJsonAsync<JsonElement>();
        var permsA2 = docA2.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).ToHashSet();
        Assert.DoesNotContain("inventory.stock.read", permsA2);

        var resB = await client.GetAsync($"/api/v1/authorization/effective-access?legalEntityId={fixture.EntityB}");
        Assert.Equal(HttpStatusCode.OK, resB.StatusCode);
        var docB = await resB.Content.ReadFromJsonAsync<JsonElement>();
        var permsB = docB.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).ToHashSet();
        Assert.DoesNotContain("banking.accounts.create", permsB);
        Assert.DoesNotContain("crm.lead.create", permsB);
    }

    [Fact]
    public async Task ProvisioningAndAwaitingGoLive_FailsClosed()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();

        var setProvisioningSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update platform.module_instance set status = 'Provisioning' where tenant_id = '{fixture.Tenant.Value}' and module_id = 'banking';
            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setProvisioningSql);

        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var mutateRes = await fixture.PostAsync(client, "/api/v1/banking/treasury-accounts", new
        {
            legalEntityId = fixture.EntityA,
            code = "BANK_PROV",
            name = "Prov Bank",
            type = "Bank",
            currencyPolicy = "SingleCurrency",
            currencyCode = "EGP",
            purpose = "Operations",
            liquidityClass = "Immediate",
            allowedUses = DefaultAllowedUses,
            maskedIdentifier = "****1234"
        });
        Assert.Equal(HttpStatusCode.Forbidden, mutateRes.StatusCode);
        var errDoc = await mutateRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("module.disabled", errDoc.GetProperty("code").GetString());
    }

    [Fact]
    public async Task UnknownModule_FailsClosedWithModuleUnknown()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        var enforcer = fixture.GetRequiredService<IModuleLifecycleEnforcer>();

        var decision = await enforcer.EvaluateAccessAsync(fixture.Tenant, "completely_unknown_fake_module", fixture.EntityA, isMutation: false);
        Assert.False(decision.Allowed);
        Assert.Equal("module.unknown", decision.DeniedReason);
    }

    [Fact]
    public async Task MissingInfrastructure_FailsClosed()
    {
        var unavailableEnforcer = new UnavailableModuleLifecycleEnforcer();
        var decision = await unavailableEnforcer.EvaluateAccessAsync(TenantId.New(), "ledger", Guid.NewGuid(), isMutation: false);
        Assert.False(decision.Allowed);
        Assert.Equal("infrastructure.unavailable", decision.DeniedReason);

        var canMutate = await unavailableEnforcer.CanMutateAsync(TenantId.New(), "ledger", Guid.NewGuid());
        Assert.False(canMutate);
    }

    [Fact]
    public void ProductionStatusEvaluation_InvalidOrCorruptStatus_FailsClosedWithModuleInvalidStatus()
    {
        // 1. Production decision logic with corrupted/non-existent status must fail closed with module.invalid_status
        const string corruptStatus = "CorruptedNonExistentStatus";
        var mutationDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus(corruptStatus, isPurchasable: false, isMutation: true);
        Assert.False(mutationDecision.Allowed);
        Assert.False(mutationDecision.IsReadOnly);
        Assert.Equal("Disabled", mutationDecision.Status);
        Assert.Equal("module.invalid_status", mutationDecision.DeniedReason);

        var readDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus(corruptStatus, isPurchasable: false, isMutation: false);
        Assert.False(readDecision.Allowed);
        Assert.Equal("module.invalid_status", readDecision.DeniedReason);

        // 2. Verified valid production statuses produce expected production decisions
        var activeDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("Active", isPurchasable: false, isMutation: true);
        Assert.True(activeDecision.Allowed);
        Assert.Null(activeDecision.DeniedReason);

        var readOnlyDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("ReadOnly", isPurchasable: false, isMutation: true);
        Assert.False(readOnlyDecision.Allowed);
        Assert.True(readOnlyDecision.IsReadOnly);
        Assert.Equal("module.lifecycle_readonly", readOnlyDecision.DeniedReason);

        var windDownDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus("WindDown", isPurchasable: false, isMutation: true);
        Assert.False(windDownDecision.Allowed);
        Assert.Equal("module.lifecycle_wind_down", windDownDecision.DeniedReason);

        // 3. Deliberate breakage verification: Any status not in the production ValidStatuses set fails closed
        var fakeStatuses = new[] { "AdminOverride", "BypassSecurity", "SuperUser", "Custom", "RANDOM_STATUS" };
        foreach (var fake in fakeStatuses)
        {
            var fakeDecision = NpgsqlModuleLifecycleEnforcer.EvaluateStatus(fake, isPurchasable: false, isMutation: true);
            Assert.False(fakeDecision.Allowed, $"Fake status '{fake}' was unexpectedly allowed.");
            Assert.Equal("module.invalid_status", fakeDecision.DeniedReason);
        }
    }

    // -------------------------------------------------------------------------
    // SECTION C: Real Business Workflow Acceptance (Sales, Purchasing, POS)
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Sales_EndToEndCommercialWorkflow_QuotationLifecycleToSalesOrderConversion()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync();
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var customerId = Guid.CreateVersion7();

        // 1. Setup Customer Party in Directory
        var setupCustomerSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into foundation_directory.party (tenant_id, id, party_type, status, display_name, display_name_normalized, created_by, updated_by, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{customerId}', 'Organization', 'Active', 'Acme Commercial Corp', 'ACME COMMERCIAL CORP', '{fixture.IdentityId.Value}', '{fixture.IdentityId.Value}', now(), now(), 1);

            insert into foundation_directory.party_role (tenant_id, party_id, role_code, status, created_by, created_at, updated_at, version, active_from)
            values ('{fixture.Tenant.Value}', '{customerId}', 'Customer', 'Active', '{fixture.IdentityId.Value}', now(), now(), 1, CURRENT_DATE);

            insert into foundation_directory.party_visibility (tenant_id, party_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{customerId}', 'TenantWide', '{Guid.CreateVersion7()}');

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupCustomerSql);

        // 2. Create Quotation in Draft state
        var createQuoteRes = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            partyId = customerId,
            currencyCode = "EGP",
            quoteDate = DateOnly.FromDateTime(DateTime.UtcNow),
            customerReference = "CUST-REF-001",
            lines = new[]
            {
                new
                {
                    description = "Commercial Advisory Package",
                    quantity = 5m,
                    unitPrice = 200m,
                    discountAmount = 0m,
                    uomCode = "EA"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, createQuoteRes.StatusCode);
        var quoteId = (await createQuoteRes.Content.ReadFromJsonAsync<JsonElement>()).GetGuid();
        Assert.NotEqual(Guid.Empty, quoteId);

        // 3. Open Quotation (Draft -> Open)
        var openQuoteRes = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations/{quoteId}/open", new
        {
            version = 1L,
            reason = "Sent to client for approval"
        });
        Assert.Equal(HttpStatusCode.OK, openQuoteRes.StatusCode);

        // 4. Accept Quotation (Open -> Accepted)
        var acceptQuoteRes = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations/{quoteId}/accept", new
        {
            revisionNumber = 1,
            acceptanceMethod = "CustomerEmail",
            evidenceReference = "EMAIL-PO-2026",
            note = "Client confirmed agreement",
            idempotencyKey = $"acc-{quoteId:N}"
        });
        Assert.Equal(HttpStatusCode.OK, acceptQuoteRes.StatusCode);

        // 5. Convert Quotation to Sales Order
        var convertRes = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations/{quoteId}/convert-to-order", new
        {
            acceptedRevision = 1,
            idempotencyKey = $"conv-{quoteId:N}"
        });
        Assert.Equal(HttpStatusCode.Created, convertRes.StatusCode);
        var orderId = (await convertRes.Content.ReadFromJsonAsync<JsonElement>()).GetGuid();
        Assert.NotEqual(Guid.Empty, orderId);

        // 6. Get Order Details and Confirm Order
        var getOrderRes = await client.GetAsync($"/api/v1/sales/legal-entities/{fixture.EntityA}/orders/{orderId}");
        Assert.Equal(HttpStatusCode.OK, getOrderRes.StatusCode);
        var orderDoc = await getOrderRes.Content.ReadFromJsonAsync<JsonElement>();
        var orderVersion = orderDoc.GetProperty("version").GetInt64();
        Assert.Equal("Draft", orderDoc.GetProperty("commercialState").GetString());

        var confirmRes = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/orders/{orderId}/confirm", new
        {
            version = orderVersion,
            idempotencyKey = $"conf-{orderId:N}",
            reason = "Order confirmed for execution"
        });
        Assert.Equal(HttpStatusCode.OK, confirmRes.StatusCode);

        // 7. Server-side Pagination Verification
        var quotesPageRes = await client.GetAsync($"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations?page=1&pageSize=5");
        Assert.Equal(HttpStatusCode.OK, quotesPageRes.StatusCode);
        var quotesPageDoc = await quotesPageRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(quotesPageDoc.GetProperty("items").GetArrayLength() >= 1);
        Assert.True(quotesPageDoc.GetProperty("totalCount").GetInt32() >= 1);

        var ordersPageRes = await client.GetAsync($"/api/v1/sales/legal-entities/{fixture.EntityA}/orders?page=1&pageSize=5");
        Assert.Equal(HttpStatusCode.OK, ordersPageRes.StatusCode);
        var ordersPageDoc = await ordersPageRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(ordersPageDoc.GetProperty("items").GetArrayLength() >= 1);
        Assert.True(ordersPageDoc.GetProperty("totalCount").GetInt32() >= 1);

        // 8. Negative Authorization / Role Isolation Verification
        // Operator A does not have permission on Entity B
        var forbidRes = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityB}/orders/{orderId}/confirm", new
        {
            version = orderVersion + 1,
            idempotencyKey = $"conf-forbidden-{orderId:N}",
            reason = "Should be rejected"
        });
        Assert.True(forbidRes.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);

        // 9. Verify Committed PostgreSQL Database State
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand($"select state, current_revision_number from business_sales.quotation where tenant_id = '{fixture.Tenant.Value}' and id = '{quoteId}'", adminConn))
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("Accepted", reader.GetString(0));
            Assert.Equal(1, reader.GetInt32(1));
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_sales.quotation_acceptance where tenant_id = '{fixture.Tenant.Value}' and quotation_id = '{quoteId}' and revision_number = 1", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select commercial_state from business_sales.sales_order where tenant_id = '{fixture.Tenant.Value}' and id = '{orderId}'", adminConn))
        {
            var state = (string)(await cmd.ExecuteScalarAsync() ?? string.Empty);
            Assert.Equal("Confirmed", state);
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_sales.sales_conversion_link where tenant_id = '{fixture.Tenant.Value}' and source_id = '{quoteId}' and target_id = '{orderId}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }
    }

    [Fact]
    public async Task Purchasing_EndToEndProcureToReceiptWorkflow_OrderApprovalAndReceivingHandoff()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var supplierId = Guid.CreateVersion7();
        var roundingPolicyId = Guid.CreateVersion7();

        // 1. Setup Supplier Party, Finbase Rounding & Currency, and Tax Capability in PostgreSQL
        var setupPurchasingSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            -- Supplier Party in Directory
            insert into foundation_directory.party (tenant_id, id, party_type, status, display_name, display_name_normalized, created_by, updated_by, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'Organization', 'Active', 'Global Logistics Supplier', 'GLOBAL LOGISTICS SUPPLIER', '{fixture.IdentityId.Value}', '{fixture.IdentityId.Value}', now(), now(), 1);

            insert into foundation_directory.party_role (tenant_id, party_id, role_code, status, created_by, created_at, updated_at, version, active_from)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'Supplier', 'Active', '{fixture.IdentityId.Value}', now(), now(), 1, CURRENT_DATE);

            insert into foundation_directory.party_visibility (tenant_id, party_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'TenantWide', '{Guid.CreateVersion7()}');

            -- Finbase Rounding Policy & Financial Policy & Legal Entity Currency
            insert into foundation_finbase.financial_rounding_policy (tenant_id, id, code, name_ar, name_en, mode, money_scale, cash_increment, status, version, created_at, updated_at, line_document_strategy)
            values ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'STANDARD', 'تقريب قياسي', 'Standard rounding', 'HalfUp', 2, 0.01000000, 'Active', 1, now(), now(), 'RoundEachLineThenSum');

            insert into foundation_finbase.financial_rounding_policy_rule (tenant_id, rounding_policy_id, rounding_context, mode)
            values
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'MoneySettlement', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'LineNetAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentSubtotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentTotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'FXBaseAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentScheduleLine', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentAllocation', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'CashRounding', 'HalfUp');

            insert into foundation_finbase.financial_policy (tenant_id, legal_entity_id, rounding_policy_id, exchange_rate_max_age_days, manual_rate_override_allowed, version, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', '{roundingPolicyId}', 7, false, 1, now());

            insert into foundation_finbase.legal_entity_currency (tenant_id, legal_entity_id, currency_code, enabled, allow_sales, allow_purchase, allow_payment, allow_manual_rate, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'EGP', true, true, true, true, false, 'Active', 1, now(), now());

            -- Tax capability set to Disabled for Entity A to decouple from external Country Pack rates
            insert into foundation_tax.tax_capability_state (tenant_id, legal_entity_id, capability, effective_from, version, updated_by, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'Disabled', '2026-01-01', 1, '{fixture.IdentityId.Value}', now());

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupPurchasingSql);

        // 2. Initialize Managed Ledger for Entity A via authoritative API
        var initLedgerRes = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/managed-setup", new
        {
            templateCode = "development-core",
            mode = "Managed"
        });
        Assert.True(initLedgerRes.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);

        // 3. Save Supplier Profile
        var saveProfileRes = await fixture.PutAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/suppliers/{supplierId}/profile", new
        {
            legalEntityId = fixture.EntityA,
            supplierPartyId = supplierId,
            supplierCode = "SUP-E2E-01",
            defaultCurrencyCode = "EGP",
            supplierReferenceRequired = false
        });
        Assert.Equal(HttpStatusCode.OK, saveProfileRes.StatusCode);

        // 4. Create Purchase Order in PendingApproval state
        var createPoRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            supplierPartyId = supplierId,
            currencyCode = "EGP",
            orderDate = DateOnly.FromDateTime(DateTime.UtcNow),
            approvalRequired = true,
            lines = new[]
            {
                new
                {
                    description = "Procured Operating Inventory",
                    unitCode = "EA",
                    quantity = 10m,
                    unitPrice = 120m,
                    priceOverrideReason = "Agreed contract tariff"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, createPoRes.StatusCode);
        var poId = (await createPoRes.Content.ReadFromJsonAsync<JsonElement>()).GetGuid();
        Assert.NotEqual(Guid.Empty, poId);

        // Verify initial PendingApproval state
        var getPoRes1 = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}");
        Assert.Equal(HttpStatusCode.OK, getPoRes1.StatusCode);
        var poDoc1 = await getPoRes1.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PendingApproval", poDoc1.GetProperty("state").GetString());

        // 5. Approve Purchase Order
        var approvePoRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}/approve", new
        {
            version = 1L,
            idempotencyKey = $"po-appr-{poId:N}",
            reason = "Approved by procurement manager"
        });
        Assert.Equal(HttpStatusCode.OK, approvePoRes.StatusCode);

        // Verify Approved state
        var getPoRes2 = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}");
        Assert.Equal(HttpStatusCode.OK, getPoRes2.StatusCode);
        var poDoc2 = await getPoRes2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Approved", poDoc2.GetProperty("state").GetString());
        var poVersion2 = poDoc2.GetProperty("version").GetInt64();

        // 6. Create Supplier Invoice from Approved PO via production API
        var createInvoiceRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}/create-supplier-invoice", new
        {
            version = poVersion2,
            idempotencyKey = $"sup-inv-{poId:N}",
            documentDate = DateOnly.FromDateTime(DateTime.UtcNow),
            postingDate = DateOnly.FromDateTime(DateTime.UtcNow),
            taxDate = DateOnly.FromDateTime(DateTime.UtcNow),
            supplierInvoiceNumber = "SUP-INV-2026-001"
        });
        Assert.Equal(HttpStatusCode.Created, createInvoiceRes.StatusCode);
        var invoiceId = (await createInvoiceRes.Content.ReadFromJsonAsync<JsonElement>()).GetGuid();
        Assert.NotEqual(Guid.Empty, invoiceId);

        // 7. Legitimate Finalization through Invoicing Production API (Zero manual SQL injection!)
        var finalizeRes = await fixture.PostAsync(client, $"/api/v1/invoicing/supplier-invoices/{invoiceId}/finalize?legalEntityId={fixture.EntityA}", new
        {
            version = 1L,
            idempotencyKey = $"inv-fin-{invoiceId:N}"
        });
        Assert.Equal(HttpStatusCode.OK, finalizeRes.StatusCode);
        var finalizedDoc = await finalizeRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Finalized", finalizedDoc.GetProperty("lifecycle").GetString());

        // Verify that business_invoicing.invoice_compliance_snapshot was created by production code
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select count(*) from business_invoicing.invoice_compliance_snapshot where tenant_id = '{fixture.Tenant.Value}' and invoice_id = '{invoiceId}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        // 8. Execute Two-Way Matching between PO and Finalized Supplier Invoice
        var getPoRes3 = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}");
        Assert.Equal(HttpStatusCode.OK, getPoRes3.StatusCode);
        var poDoc3 = await getPoRes3.Content.ReadFromJsonAsync<JsonElement>();
        var poVersion3 = poDoc3.GetProperty("version").GetInt64();

        var matchRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}/match", new
        {
            version = poVersion3,
            supplierInvoiceId = invoiceId,
            basis = "TwoWay",
            quantityTolerance = 0.5m,
            priceAbsoluteTolerance = 10m,
            pricePercentageTolerance = 5m,
            taxTolerance = 5m,
            idempotencyKey = $"match-{poId:N}"
        });
        Assert.Equal(HttpStatusCode.OK, matchRes.StatusCode);
        var matchDoc = await matchRes.Content.ReadFromJsonAsync<JsonElement>();
        var matchState = matchDoc.GetProperty("state").GetString();
        Assert.True(matchState is "Matched" or "WithinTolerance");

        // 9. Negative Authorization / Role Isolation Verification
        var forbidRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityB}/purchase-orders/{poId}/approve", new
        {
            version = 1L,
            idempotencyKey = $"po-forbid-{poId:N}",
            reason = "Should fail cross-entity"
        });
        Assert.True(forbidRes.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);

        // 10. Verify Committed PostgreSQL Database State
        await using (var cmd = new NpgsqlCommand($"select state, approval_state from business_purchasing.purchase_order where tenant_id = '{fixture.Tenant.Value}' and id = '{poId}'", adminConn))
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("Approved", reader.GetString(0));
            Assert.Equal("Approved", reader.GetString(1));
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_purchasing.purchase_order_approval where tenant_id = '{fixture.Tenant.Value}' and purchase_order_id = '{poId}' and decision = 'Approved'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_purchasing.purchase_order_match_result where tenant_id = '{fixture.Tenant.Value}' and purchase_order_id = '{poId}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }
    }

    [Fact]
    public async Task Purchasing_PhysicalStockReceipt_ExecutesInventoryMovementAndSeparatesServiceProcurement()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var supplierId = Guid.CreateVersion7();
        var warehouseId = Guid.CreateVersion7();
        var locationId = Guid.CreateVersion7();
        var uomId = Guid.CreateVersion7();
        var templateId = Guid.CreateVersion7();
        var variantId = Guid.CreateVersion7();
        var roundingPolicyId = Guid.CreateVersion7();

        // 1. Setup Supplier, Warehouse, Location, and Stockable Catalog Product
        var setupStockSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            -- Supplier
            insert into foundation_directory.party (tenant_id, id, party_type, status, display_name, display_name_normalized, created_by, updated_by, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'Organization', 'Active', 'Industrial Hardware Supplier', 'INDUSTRIAL HARDWARE SUPPLIER', '{fixture.IdentityId.Value}', '{fixture.IdentityId.Value}', now(), now(), 1);

            insert into foundation_directory.party_role (tenant_id, party_id, role_code, status, created_by, created_at, updated_at, version, active_from)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'Supplier', 'Active', '{fixture.IdentityId.Value}', now(), now(), 1, CURRENT_DATE);

            insert into foundation_directory.party_visibility (tenant_id, party_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'TenantWide', '{Guid.CreateVersion7()}');

            -- Finbase Rounding Policy & Financial Policy & Legal Entity Currency
            insert into foundation_finbase.financial_rounding_policy (tenant_id, id, code, name_ar, name_en, mode, money_scale, cash_increment, status, version, created_at, updated_at, line_document_strategy)
            values ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'STANDARD', 'تقريب قياسي', 'Standard rounding', 'HalfUp', 2, 0.01000000, 'Active', 1, now(), now(), 'RoundEachLineThenSum');

            insert into foundation_finbase.financial_rounding_policy_rule (tenant_id, rounding_policy_id, rounding_context, mode)
            values
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'MoneySettlement', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'LineNetAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentSubtotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentTotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'FXBaseAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentScheduleLine', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentAllocation', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'CashRounding', 'HalfUp');

            insert into foundation_finbase.financial_policy (tenant_id, legal_entity_id, rounding_policy_id, exchange_rate_max_age_days, manual_rate_override_allowed, version, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', '{roundingPolicyId}', 7, false, 1, now());

            insert into foundation_finbase.legal_entity_currency (tenant_id, legal_entity_id, currency_code, enabled, allow_sales, allow_purchase, allow_payment, allow_manual_rate, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'EGP', true, true, true, true, false, 'Active', 1, now(), now());

            -- Tax capability set to Disabled for Entity A to decouple from external Country Pack rates
            insert into foundation_tax.tax_capability_state (tenant_id, legal_entity_id, capability, effective_from, version, updated_by, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'Disabled', '2026-01-01', 1, '{fixture.IdentityId.Value}', now());

            -- Warehouse & Location
            insert into business_inventory.warehouse (tenant_id, id, legal_entity_id, branch_id, code, name, status, location_mode, default_location_id, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{warehouseId}', '{fixture.EntityA}', '{fixture.BranchA1}', 'WH_REC_01', 'Receiving Warehouse', 'Active', 'WarehouseOnly', '{locationId}', now(), now(), 1);

            insert into business_inventory.location (tenant_id, id, legal_entity_id, warehouse_id, parent_location_id, code, name, location_type, hidden, can_hold_stock, can_receive_into, can_pick_from, status, created_at)
            values ('{fixture.Tenant.Value}', '{locationId}', '{fixture.EntityA}', '{warehouseId}', null, 'LOC_IN_01', 'Inbound Bay 1', 'Default', true, true, true, true, 'Active', now());

            insert into business_inventory.inventory_policy(tenant_id, legal_entity_id, adjustment_approval_mode, separation_of_duties, operational_cutoff_date, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'DirectConfirm', true, null, 1, now(), now());

            insert into business_inventory.product_inventory_profile (tenant_id, id, legal_entity_id, product_variant_id, inventory_state, tracking_mode, valuation_mode, costing_method, negative_stock_policy, default_warehouse_id, reservation_mode, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{fixture.EntityA}', '{variantId}', 'StockTracked', 'Quantity', 'NonValuated', null, 'Disallow', '{warehouseId}', 'Disabled', 'Active', 1, now(), now());

            -- Catalog UOM, Template, Variant
            insert into foundation_catalog.uom (tenant_id, id, code, name_ar, name_en, dimension, allow_fraction, precision, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{uomId}', 'EA', 'قطعة', 'Each', 'Count', false, 0, 'Active', 1, now(), now());

            insert into foundation_catalog.product_template (tenant_id, id, display_name, display_name_normalized, name_ar, name_en, product_nature, status, created_at, updated_at, version, product_source, product_template_code)
            values ('{fixture.Tenant.Value}', '{templateId}', 'Heavy Bolt M12', 'HEAVY BOLT M12', 'مسمار صلب', 'Heavy Bolt M12', 'Goods', 'Active', now(), now(), 1, 'Manual', 'PT-BOLT-M12');

            insert into foundation_catalog.product_visibility (tenant_id, template_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{templateId}', 'TenantWide', '{Guid.CreateVersion7()}');

            insert into foundation_catalog.product_variant (tenant_id, id, product_template_id, sku, normalized_sku, is_default_variant, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{variantId}', '{templateId}', 'SKU-BOLT-01', 'SKU-BOLT-01', true, 'Active', 1, now(), now());

            insert into foundation_catalog.product_uom (tenant_id, id, variant_id, uom_id, factor_to_base, is_base, effective_from, status, version, usage_flags)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{variantId}', '{uomId}', 1, true, now() - interval '1 day', 'Active', 1, '{{Selling,Buying}}');

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupStockSql);

        // 2. Initialize Managed Ledger for Entity A to open accounting periods
        var initLedgerRes = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/managed-setup", new
        {
            templateCode = "development-core",
            mode = "Managed"
        });
        Assert.True(initLedgerRes.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);

        // 2. Configure Supplier Profile
        await fixture.PutAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/suppliers/{supplierId}/profile", new
        {
            legalEntityId = fixture.EntityA,
            supplierPartyId = supplierId,
            supplierCode = "SUP-STOCK-01",
            defaultCurrencyCode = "EGP",
            supplierReferenceRequired = false
        });

        // 3. Create PO with 1 Stockable Goods Line and 1 Service Non-Stocked Line
        var createPoRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            supplierPartyId = supplierId,
            currencyCode = "EGP",
            orderDate = DateOnly.FromDateTime(DateTime.UtcNow),
            approvalRequired = true,
            lines = new[]
            {
                new
                {
                    productVariantId = (Guid?)variantId,
                    unitOfMeasureId = (Guid?)uomId,
                    description = "Heavy Bolt M12 Stockable Goods",
                    unitCode = "EA",
                    quantity = 10m,
                    unitPrice = 25m,
                    priceOverrideReason = (string?)"Bulk order discount"
                },
                new
                {
                    productVariantId = (Guid?)null,
                    unitOfMeasureId = (Guid?)null,
                    description = "Machinery Inspection Service",
                    unitCode = "EA",
                    quantity = 1m,
                    unitPrice = 500m,
                    priceOverrideReason = (string?)"Contracted inspection service fee"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, createPoRes.StatusCode);
        var poDoc = await createPoRes.Content.ReadFromJsonAsync<JsonElement>();
        var poId = poDoc.GetGuid();

        // 4. Approve PO
        var approveRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}/approve", new
        {
            version = 1L,
            idempotencyKey = $"appr-rec-{poId:N}",
            reason = "Approved for physical intake"
        });
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);

        // Fetch approved PO details to obtain line IDs
        var getPoRes = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}");
        Assert.Equal(HttpStatusCode.OK, getPoRes.StatusCode);
        var approvedPoDoc = await getPoRes.Content.ReadFromJsonAsync<JsonElement>();
        var approvedVersion = approvedPoDoc.GetProperty("version").GetInt64();
        var linesArray = approvedPoDoc.GetProperty("lines");
        var stockLineId = linesArray[0].GetProperty("id").GetGuid();
        var serviceLineId = linesArray[1].GetProperty("id").GetGuid();

        // 5. Execute Physical Stock Receipt for the stockable line
        var receiveRes = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders/{poId}/receive", new
        {
            legalEntityId = fixture.EntityA,
            version = approvedVersion,
            idempotencyKey = $"rec-phys-{poId:N}",
            operationalDate = DateOnly.FromDateTime(DateTime.UtcNow),
            postingDate = DateOnly.FromDateTime(DateTime.UtcNow),
            lines = new[]
            {
                new
                {
                    purchaseOrderLineId = stockLineId,
                    productVariantId = variantId,
                    warehouseId = warehouseId,
                    locationId = (Guid?)locationId,
                    unitOfMeasureId = uomId,
                    quantity = 10m
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, receiveRes.StatusCode);
        var receiveDoc = await receiveRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(receiveDoc.GetProperty("receiptState").GetString() is "PartiallyReceived" or "Completed");

        // 6. Verify in PostgreSQL:
        // - purchase_order_receipt_link is recorded
        // - Stockable line shows received_quantity = 10
        // - Service line shows received_quantity = 0 (semantically decoupled from physical inventory intake)
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_purchasing.purchase_order_receipt_link where tenant_id = '{fixture.Tenant.Value}' and purchase_order_id = '{poId}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select received_quantity from business_purchasing.purchase_order_line where tenant_id = '{fixture.Tenant.Value}' and id = '{stockLineId}'", adminConn))
        {
            var qty = (decimal)(await cmd.ExecuteScalarAsync() ?? 0m);
            Assert.Equal(10m, qty);
        }

        await using (var cmd = new NpgsqlCommand($"select received_quantity from business_purchasing.purchase_order_line where tenant_id = '{fixture.Tenant.Value}' and id = '{serviceLineId}'", adminConn))
        {
            var qty = (decimal)(await cmd.ExecuteScalarAsync() ?? 0m);
            Assert.Equal(0m, qty);
        }
    }

    [Fact]
    public async Task POS_Case1_CompletedCheckout_ClosesSessionAndMatchesDrawerCash()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var paymentAccountId = Guid.CreateVersion7();
        var uomId = Guid.CreateVersion7();
        var templateId = Guid.CreateVersion7();
        var variantId = Guid.CreateVersion7();
        var priceListId = Guid.CreateVersion7();
        var priceListVersionId = Guid.CreateVersion7();
        var roundingPolicyId = Guid.CreateVersion7();

        // 1. Seed Finbase Rounding, Currency, Payment Account, Catalog, and Pricing
        var setupPosDataSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into foundation_finbase.financial_rounding_policy (tenant_id, id, code, name_ar, name_en, mode, money_scale, cash_increment, status, version, created_at, updated_at, line_document_strategy)
            values ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'STANDARD', 'تقريب قياسي', 'Standard rounding', 'HalfUp', 2, 0.01000000, 'Active', 1, now(), now(), 'RoundEachLineThenSum');

            insert into foundation_finbase.financial_rounding_policy_rule (tenant_id, rounding_policy_id, rounding_context, mode)
            values
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'MoneySettlement', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'LineNetAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentSubtotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentTotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'FXBaseAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentScheduleLine', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentAllocation', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'CashRounding', 'HalfUp');

            insert into foundation_finbase.financial_policy (tenant_id, legal_entity_id, rounding_policy_id, exchange_rate_max_age_days, manual_rate_override_allowed, version, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', '{roundingPolicyId}', 7, false, 1, now());

            insert into foundation_finbase.legal_entity_currency (tenant_id, legal_entity_id, currency_code, enabled, allow_sales, allow_purchase, allow_payment, allow_manual_rate, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'EGP', true, true, true, true, false, 'Active', 1, now(), now());

            insert into finance_payments.payment_account (tenant_id, id, legal_entity_id, branch_id, code, account_type, status, currency_policy, currency_code, name, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{paymentAccountId}', '{fixture.EntityA}', '{fixture.BranchA1}', 'POS_CASH_01', 'Cashbox', 'Active', 'SingleCurrency', 'EGP', 'POS Drawer Cashbox', now(), now(), 1);

            insert into finance_payments.payment_method_config (tenant_id, id, legal_entity_id, method, status, effective_from, payment_account_id, branch_id, channel, created_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{fixture.EntityA}', 'Cash', 'Active', CURRENT_DATE, '{paymentAccountId}', '{fixture.BranchA1}', 'POS', now());

            insert into foundation_catalog.uom (tenant_id, id, code, name_ar, name_en, dimension, allow_fraction, precision, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{uomId}', 'EA', 'قطعة', 'Each', 'Count', false, 0, 'Active', 1, now(), now());

            insert into foundation_catalog.product_template (tenant_id, id, display_name, display_name_normalized, name_ar, name_en, product_nature, status, created_at, updated_at, version, product_source, product_template_code)
            values ('{fixture.Tenant.Value}', '{templateId}', 'POS Retail Beverage', 'POS RETAIL BEVERAGE', 'مشروب تجزئة', 'POS Retail Beverage', 'Goods', 'Active', now(), now(), 1, 'Manual', 'PT-POS-C1');

            insert into foundation_catalog.product_visibility (tenant_id, template_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{templateId}', 'TenantWide', '{Guid.CreateVersion7()}');

            insert into foundation_catalog.product_variant (tenant_id, id, product_template_id, sku, normalized_sku, is_default_variant, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{variantId}', '{templateId}', 'SKU-POS-C1', 'SKU-POS-C1', true, 'Active', 1, now(), now());

            insert into foundation_catalog.product_uom (tenant_id, id, variant_id, uom_id, factor_to_base, is_base, effective_from, status, version, usage_flags)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{variantId}', '{uomId}', 1, true, now() - interval '1 day', 'Active', 1, '{{Selling,Buying}}');

            insert into foundation_pricing.price_list (tenant_id, id, legal_entity_id, code, name, direction, currency_code, entity_scope_type, currency_policy, status, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{priceListId}', '{fixture.EntityA}', 'PL-POS-C1', 'POS Retail Price List', 'Selling', 'EGP', 'SingleLegalEntity', 'ExactCurrency', 'Active', now(), now(), 1);

            insert into foundation_pricing.price_list_version (tenant_id, id, price_list_id, version_no, status, effective_from, created_by, created_at, version)
            values ('{fixture.Tenant.Value}', '{priceListVersionId}', '{priceListId}', 1, 'Draft', CURRENT_DATE, '{fixture.IdentityId.Value}', now(), 1);

            insert into foundation_pricing.price_entry (tenant_id, id, price_list_version_id, variant_id, uom_id, min_quantity, unit_price, status, version, created_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{priceListVersionId}', '{variantId}', '{uomId}', 0, 50.00, 'Active', 1, now());

            update foundation_pricing.price_list_version set status = 'Active', activated_at = now() where id = '{priceListVersionId}';

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupPosDataSql);

        // Initialize Managed Ledger for Entity A to support POS cash posting
        var initLedgerRes = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/managed-setup", new
        {
            templateCode = "development-core",
            mode = "Managed"
        });
        Assert.True(initLedgerRes.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);

        // 2. Register & Terminal
        var createRegRes = await fixture.PostAsync(client, "/api/v1/pos/registers", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "REG_C1_01",
            name = "Checkout Register Case 1",
            currencyCode = "EGP",
            offlineEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, createRegRes.StatusCode);
        var registerId = (await createRegRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var regTermRes = await fixture.PostAsync(client, $"/api/v1/pos/registers/{registerId}/terminals", new
        {
            registerId,
            deviceIdentity = "TERM_C1_01",
            displayName = "Terminal C1"
        });
        Assert.Equal(HttpStatusCode.Created, regTermRes.StatusCode);
        var terminalId = (await regTermRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // 3. Open POS Session with 100.00 Opening Float
        var openSessionRes = await fixture.PostAsync(client, $"/api/v1/pos/legal-entities/{fixture.EntityA}/sessions", new
        {
            registerId,
            terminalId,
            cashierUserId = fixture.IdentityId.Value,
            businessDate = DateOnly.FromDateTime(DateTime.UtcNow),
            openingFloat = 100.00m,
            currencyCode = "EGP"
        });
        Assert.Equal(HttpStatusCode.Created, openSessionRes.StatusCode);
        var sessionId = (await openSessionRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // 4. Cart & Line (2 items @ 50 = 100.00)
        var createCartRes = await fixture.PostAsync(client, "/api/v1/pos/carts", new { sessionId, currencyCode = "EGP" });
        Assert.Equal(HttpStatusCode.Created, createCartRes.StatusCode);
        var cartId = (await createCartRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var addLineRes = await fixture.PostAsync(client, $"/api/v1/pos/carts/{cartId}/lines", new
        {
            variantId,
            description = "POS Retail Beverage",
            uomCode = "EA",
            quantity = 2m,
            unitPrice = 50m,
            taxAmount = 0m,
            discountAmount = 0m,
            expectedVersion = 1,
            legalEntityId = fixture.EntityA,
            productTemplateId = templateId,
            unitOfMeasureId = uomId,
            priceListId = priceListId
        });
        Assert.Equal(HttpStatusCode.Created, addLineRes.StatusCode);
        var cartDoc = await addLineRes.Content.ReadFromJsonAsync<JsonElement>();
        var grandTotal = cartDoc.GetProperty("grandTotal").GetDecimal();
        Assert.Equal(100.00m, grandTotal);

        // 5. Cash Checkout
        var checkoutRes = await fixture.PostAsync(client, "/api/v1/pos/checkout", new
        {
            cartId,
            idempotencyKey = $"chk-{cartId:N}",
            tenders = new[] { new { method = "Cash", amount = grandTotal, paymentAccountId = paymentAccountId } }
        });
        Assert.Equal(HttpStatusCode.Accepted, checkoutRes.StatusCode);
        var checkoutDoc = await checkoutRes.Content.ReadFromJsonAsync<JsonElement>();
        var checkoutId = checkoutDoc.GetProperty("checkoutId").GetGuid();
        var checkoutState = checkoutDoc.GetProperty("state").GetString();
        Assert.True(checkoutState is "Completed" or "CompletionPending");
        Assert.Equal("Captured", checkoutDoc.GetProperty("paymentState").GetString());

        // 6. Cash Count & Session Close (100 float + 100 cash sale = 200.00)
        var closeRes = await fixture.PostAsync(client, $"/api/v1/pos/sessions/{sessionId}/close", new
        {
            sessionId,
            countedCash = 200.00m,
            varianceReason = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, closeRes.StatusCode);
        var closedSessionDoc = await closeRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Closed", closedSessionDoc.GetProperty("status").GetString());
        Assert.Equal(0.00m, closedSessionDoc.GetProperty("variance").GetDecimal());

        // 7. PostgreSQL Database Integrity Assertions
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand($"select state, total_amount from business_pos.pos_checkout where tenant_id = '{fixture.Tenant.Value}' and id = '{checkoutId}'", adminConn))
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            var dbState = reader.GetString(0);
            Assert.True(dbState is "Completed" or "CompletionPending");
            Assert.Equal(100.00m, reader.GetDecimal(1));
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_sale where tenant_id = '{fixture.Tenant.Value}' and checkout_id = '{checkoutId}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_tender where tenant_id = '{fixture.Tenant.Value}' and checkout_id = '{checkoutId}' and method = 'Cash'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }
    }

    [Fact]
    public async Task POS_Case2_CompletionPendingWithDurableRecovery_SessionCloseAllowedAndRecovers()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var paymentAccountId = Guid.CreateVersion7();
        var uomId = Guid.CreateVersion7();
        var templateId = Guid.CreateVersion7();
        var variantId = Guid.CreateVersion7();
        var priceListId = Guid.CreateVersion7();
        var priceListVersionId = Guid.CreateVersion7();
        var roundingPolicyId = Guid.CreateVersion7();

        // 1. Seed POS prerequisite structures
        var setupPosDataSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into foundation_finbase.financial_rounding_policy (tenant_id, id, code, name_ar, name_en, mode, money_scale, cash_increment, status, version, created_at, updated_at, line_document_strategy)
            values ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'STANDARD', 'تقريب قياسي', 'Standard rounding', 'HalfUp', 2, 0.01000000, 'Active', 1, now(), now(), 'RoundEachLineThenSum');

            insert into foundation_finbase.financial_rounding_policy_rule (tenant_id, rounding_policy_id, rounding_context, mode)
            values
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'MoneySettlement', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'LineNetAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentSubtotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentTotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'FXBaseAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentScheduleLine', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentAllocation', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'CashRounding', 'HalfUp');

            insert into foundation_finbase.financial_policy (tenant_id, legal_entity_id, rounding_policy_id, exchange_rate_max_age_days, manual_rate_override_allowed, version, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', '{roundingPolicyId}', 7, false, 1, now());

            insert into foundation_finbase.legal_entity_currency (tenant_id, legal_entity_id, currency_code, enabled, allow_sales, allow_purchase, allow_payment, allow_manual_rate, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'EGP', true, true, true, true, false, 'Active', 1, now(), now());

            insert into finance_payments.payment_account (tenant_id, id, legal_entity_id, branch_id, code, account_type, status, currency_policy, currency_code, name, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{paymentAccountId}', '{fixture.EntityA}', '{fixture.BranchA1}', 'POS_CASH_02', 'Cashbox', 'Active', 'SingleCurrency', 'EGP', 'POS Drawer Cashbox 2', now(), now(), 1);

            insert into finance_payments.payment_method_config (tenant_id, id, legal_entity_id, method, status, effective_from, payment_account_id, branch_id, channel, created_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{fixture.EntityA}', 'Cash', 'Active', CURRENT_DATE, '{paymentAccountId}', '{fixture.BranchA1}', 'POS', now());

            insert into foundation_catalog.uom (tenant_id, id, code, name_ar, name_en, dimension, allow_fraction, precision, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{uomId}', 'EA', 'قطعة', 'Each', 'Count', false, 0, 'Active', 1, now(), now());

            insert into foundation_catalog.product_template (tenant_id, id, display_name, display_name_normalized, name_ar, name_en, product_nature, status, created_at, updated_at, version, product_source, product_template_code)
            values ('{fixture.Tenant.Value}', '{templateId}', 'POS Retail Item C2', 'POS RETAIL ITEM C2', 'منتج تجزئة', 'POS Retail Item C2', 'Goods', 'Active', now(), now(), 1, 'Manual', 'PT-POS-C2');

            insert into foundation_catalog.product_visibility (tenant_id, template_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{templateId}', 'TenantWide', '{Guid.CreateVersion7()}');

            insert into foundation_catalog.product_variant (tenant_id, id, product_template_id, sku, normalized_sku, is_default_variant, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{variantId}', '{templateId}', 'SKU-POS-C2', 'SKU-POS-C2', true, 'Active', 1, now(), now());

            insert into foundation_catalog.product_uom (tenant_id, id, variant_id, uom_id, factor_to_base, is_base, effective_from, status, version, usage_flags)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{variantId}', '{uomId}', 1, true, now() - interval '1 day', 'Active', 1, '{{Selling,Buying}}');

            insert into foundation_pricing.price_list (tenant_id, id, legal_entity_id, code, name, direction, currency_code, entity_scope_type, currency_policy, status, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{priceListId}', '{fixture.EntityA}', 'PL-POS-C2', 'POS Retail Price List 2', 'Selling', 'EGP', 'SingleLegalEntity', 'ExactCurrency', 'Active', now(), now(), 1);

            insert into foundation_pricing.price_list_version (tenant_id, id, price_list_id, version_no, status, effective_from, created_by, created_at, version)
            values ('{fixture.Tenant.Value}', '{priceListVersionId}', '{priceListId}', 1, 'Draft', CURRENT_DATE, '{fixture.IdentityId.Value}', now(), 1);

            insert into foundation_pricing.price_entry (tenant_id, id, price_list_version_id, variant_id, uom_id, min_quantity, unit_price, status, version, created_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{priceListVersionId}', '{variantId}', '{uomId}', 0, 75.00, 'Active', 1, now());

            update foundation_pricing.price_list_version set status = 'Active', activated_at = now() where id = '{priceListVersionId}';

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupPosDataSql);

        // Initialize Managed Ledger for Entity A to support POS cash posting
        var initLedgerRes = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/managed-setup", new
        {
            templateCode = "development-core",
            mode = "Managed"
        });
        Assert.True(initLedgerRes.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);

        // 2. Register & Terminal
        var createRegRes = await fixture.PostAsync(client, "/api/v1/pos/registers", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "REG_C2_01",
            name = "Checkout Register Case 2",
            currencyCode = "EGP",
            offlineEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, createRegRes.StatusCode);
        var registerId = (await createRegRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var regTermRes = await fixture.PostAsync(client, $"/api/v1/pos/registers/{registerId}/terminals", new
        {
            registerId,
            deviceIdentity = "TERM_C2_01",
            displayName = "Terminal C2"
        });
        Assert.Equal(HttpStatusCode.Created, regTermRes.StatusCode);
        var terminalId = (await regTermRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // 3. Open POS Session with 100.00 Opening Float
        var openSessionRes = await fixture.PostAsync(client, $"/api/v1/pos/legal-entities/{fixture.EntityA}/sessions", new
        {
            registerId,
            terminalId,
            cashierUserId = fixture.IdentityId.Value,
            businessDate = DateOnly.FromDateTime(DateTime.UtcNow),
            openingFloat = 100.00m,
            currencyCode = "EGP"
        });
        Assert.Equal(HttpStatusCode.Created, openSessionRes.StatusCode);
        var sessionId = (await openSessionRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // 4. Cart & Line (1 item @ 75 = 75.00)
        var createCartRes = await fixture.PostAsync(client, "/api/v1/pos/carts", new { sessionId, currencyCode = "EGP" });
        Assert.Equal(HttpStatusCode.Created, createCartRes.StatusCode);
        var cartId = (await createCartRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var addLineRes = await fixture.PostAsync(client, $"/api/v1/pos/carts/{cartId}/lines", new
        {
            variantId,
            description = "POS Retail Item C2",
            uomCode = "EA",
            quantity = 1m,
            unitPrice = 75m,
            taxAmount = 0m,
            discountAmount = 0m,
            expectedVersion = 1,
            legalEntityId = fixture.EntityA,
            productTemplateId = templateId,
            unitOfMeasureId = uomId,
            priceListId = priceListId
        });
        Assert.Equal(HttpStatusCode.Created, addLineRes.StatusCode);

        // 5. Checkout with Cash 75.00
        var checkoutRes = await fixture.PostAsync(client, "/api/v1/pos/checkout", new
        {
            cartId,
            idempotencyKey = $"chk-{cartId:N}",
            tenders = new[] { new { method = "Cash", amount = 75.00m, paymentAccountId = paymentAccountId } }
        });
        Assert.Equal(HttpStatusCode.Accepted, checkoutRes.StatusCode);
        var checkoutDoc = await checkoutRes.Content.ReadFromJsonAsync<JsonElement>();
        var checkoutId = checkoutDoc.GetProperty("checkoutId").GetGuid();

        // 6. Simulate deferred downstream condition: checkout in CompletionPending with durable outbox recovery
        await fixture.ExecuteAdminSqlAsync($@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            update business_pos.pos_checkout set state = 'CompletionPending' where tenant_id = '{fixture.Tenant.Value}' and id = '{checkoutId}';
            insert into platform.outbox_message (id, message_type, payload, tenant_id, occurred_at, correlation_id, causation_id, source_module, trace_parent, status)
            values ('{Guid.CreateVersion7()}', 'PosCheckoutRecoveryRequiredV1', '{JsonSerializer.Serialize(new { tenantId = fixture.Tenant.Value, checkoutId })}', '{fixture.Tenant.Value}', now(), '{checkoutId}', '{checkoutId}', 'pos', null, 'Pending');
            reset app.tenant_id;
            reset role;
        ");

        // 7. Cashier reconciliation & session close MUST SUCCEED because physical drawer contains the cash (100 float + 75 sale = 175.00)
        var closeRes = await fixture.PostAsync(client, $"/api/v1/pos/sessions/{sessionId}/close", new
        {
            sessionId,
            countedCash = 175.00m,
            varianceReason = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, closeRes.StatusCode);
        var closedSessionDoc = await closeRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Closed", closedSessionDoc.GetProperty("status").GetString());
        Assert.Equal(0.00m, closedSessionDoc.GetProperty("variance").GetDecimal());

        // 8. Downstream Recovery executes asynchronously or via recover endpoint
        var recoverRes = await fixture.PostAsync(client, $"/api/v1/pos/checkouts/{checkoutId}/recover", new { });
        Assert.True(recoverRes.StatusCode is HttpStatusCode.OK or HttpStatusCode.Accepted);
        var recoveredDoc = await recoverRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", recoveredDoc.GetProperty("state").GetString());

        // 9. Verify PostgreSQL DB state
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand($"select state from business_pos.pos_checkout where tenant_id = '{fixture.Tenant.Value}' and id = '{checkoutId}'", adminConn))
        {
            var finalState = (string)(await cmd.ExecuteScalarAsync() ?? string.Empty);
            Assert.Equal("Completed", finalState);
        }
    }

    [Fact]
    public async Task POS_Case3_UnsafePendingCheckout_PreventsSessionClose()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var paymentAccountId = Guid.CreateVersion7();

        // 1. Setup minimal register & session
        var setupSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into finance_payments.payment_account (tenant_id, id, legal_entity_id, branch_id, code, account_type, status, currency_policy, currency_code, name, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{paymentAccountId}', '{fixture.EntityA}', '{fixture.BranchA1}', 'POS_CASH_03', 'Cashbox', 'Active', 'SingleCurrency', 'EGP', 'POS Drawer Cashbox 3', now(), now(), 1);

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupSql);

        var createRegRes = await fixture.PostAsync(client, "/api/v1/pos/registers", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "REG_C3_01",
            name = "Register Case 3",
            currencyCode = "EGP",
            offlineEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, createRegRes.StatusCode);
        var registerId = (await createRegRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var regTermRes = await fixture.PostAsync(client, $"/api/v1/pos/registers/{registerId}/terminals", new
        {
            registerId,
            deviceIdentity = "TERM_C3_01",
            displayName = "Terminal C3"
        });
        Assert.Equal(HttpStatusCode.Created, regTermRes.StatusCode);
        var terminalId = (await regTermRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var openSessionRes = await fixture.PostAsync(client, $"/api/v1/pos/legal-entities/{fixture.EntityA}/sessions", new
        {
            registerId,
            terminalId,
            cashierUserId = fixture.IdentityId.Value,
            businessDate = DateOnly.FromDateTime(DateTime.UtcNow),
            openingFloat = 100.00m,
            currencyCode = "EGP"
        });
        Assert.Equal(HttpStatusCode.Created, openSessionRes.StatusCode);
        var sessionId = (await openSessionRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // 2. Create Cart and Hold it
        var createCartRes = await fixture.PostAsync(client, "/api/v1/pos/carts", new { sessionId, currencyCode = "EGP" });
        Assert.Equal(HttpStatusCode.Created, createCartRes.StatusCode);
        var cartId = (await createCartRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var holdRes = await fixture.PostAsync(client, $"/api/v1/pos/carts/{cartId}/hold", new { });
        Assert.Equal(HttpStatusCode.OK, holdRes.StatusCode);

        // 3. Attempt to close session while held cart exists: BLOCKED
        var closeRes = await fixture.PostAsync(client, $"/api/v1/pos/sessions/{sessionId}/close", new
        {
            sessionId,
            countedCash = 100.00m,
            varianceReason = (string?)null
        });
        Assert.True(closeRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.InternalServerError);
        var errBody = await closeRes.Content.ReadAsStringAsync();
        Assert.Contains("pos.session_has_held_cart", errBody);

        // 4. Verify in DB: session remains Open
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"select status from business_pos.pos_session where tenant_id = '{fixture.Tenant.Value}' and id = '{sessionId}'", adminConn))
        {
            var status = (string)(await cmd.ExecuteScalarAsync() ?? string.Empty);
            Assert.Equal("Open", status);
        }
    }

    [Fact]
    public async Task POS_Case4_IdempotentRecoveryRetries_ZeroDuplicateSalesOrCashMovements()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var paymentAccountId = Guid.CreateVersion7();
        var uomId = Guid.CreateVersion7();
        var templateId = Guid.CreateVersion7();
        var variantId = Guid.CreateVersion7();
        var priceListId = Guid.CreateVersion7();
        var priceListVersionId = Guid.CreateVersion7();
        var roundingPolicyId = Guid.CreateVersion7();

        // 1. Seed POS prerequisite structures
        var setupPosDataSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into foundation_finbase.financial_rounding_policy (tenant_id, id, code, name_ar, name_en, mode, money_scale, cash_increment, status, version, created_at, updated_at, line_document_strategy)
            values ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'STANDARD', 'تقريب قياسي', 'Standard rounding', 'HalfUp', 2, 0.01000000, 'Active', 1, now(), now(), 'RoundEachLineThenSum');

            insert into foundation_finbase.financial_rounding_policy_rule (tenant_id, rounding_policy_id, rounding_context, mode)
            values
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'MoneySettlement', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'LineNetAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentSubtotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'DocumentTotal', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'FXBaseAmount', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentScheduleLine', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'PaymentAllocation', 'HalfUp'),
                ('{fixture.Tenant.Value}', '{roundingPolicyId}', 'CashRounding', 'HalfUp');

            insert into foundation_finbase.financial_policy (tenant_id, legal_entity_id, rounding_policy_id, exchange_rate_max_age_days, manual_rate_override_allowed, version, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', '{roundingPolicyId}', 7, false, 1, now());

            insert into foundation_finbase.legal_entity_currency (tenant_id, legal_entity_id, currency_code, enabled, allow_sales, allow_purchase, allow_payment, allow_manual_rate, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityA}', 'EGP', true, true, true, true, false, 'Active', 1, now(), now());

            insert into finance_payments.payment_account (tenant_id, id, legal_entity_id, branch_id, code, account_type, status, currency_policy, currency_code, name, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{paymentAccountId}', '{fixture.EntityA}', '{fixture.BranchA1}', 'POS_CASH_04', 'Cashbox', 'Active', 'SingleCurrency', 'EGP', 'POS Drawer Cashbox 4', now(), now(), 1);

            insert into finance_payments.payment_method_config (tenant_id, id, legal_entity_id, method, status, effective_from, payment_account_id, branch_id, channel, created_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{fixture.EntityA}', 'Cash', 'Active', CURRENT_DATE, '{paymentAccountId}', '{fixture.BranchA1}', 'POS', now());

            insert into foundation_catalog.uom (tenant_id, id, code, name_ar, name_en, dimension, allow_fraction, precision, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{uomId}', 'EA', 'قطعة', 'Each', 'Count', false, 0, 'Active', 1, now(), now());

            insert into foundation_catalog.product_template (tenant_id, id, display_name, display_name_normalized, name_ar, name_en, product_nature, status, created_at, updated_at, version, product_source, product_template_code)
            values ('{fixture.Tenant.Value}', '{templateId}', 'POS Retail Item C4', 'POS RETAIL ITEM C4', 'منتج تجزئة', 'POS Retail Item C4', 'Goods', 'Active', now(), now(), 1, 'Manual', 'PT-POS-C4');

            insert into foundation_catalog.product_visibility (tenant_id, template_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{templateId}', 'TenantWide', '{Guid.CreateVersion7()}');

            insert into foundation_catalog.product_variant (tenant_id, id, product_template_id, sku, normalized_sku, is_default_variant, status, version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{variantId}', '{templateId}', 'SKU-POS-C4', 'SKU-POS-C4', true, 'Active', 1, now(), now());

            insert into foundation_catalog.product_uom (tenant_id, id, variant_id, uom_id, factor_to_base, is_base, effective_from, status, version, usage_flags)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{variantId}', '{uomId}', 1, true, now() - interval '1 day', 'Active', 1, '{{Selling,Buying}}');

            insert into foundation_pricing.price_list (tenant_id, id, legal_entity_id, code, name, direction, currency_code, entity_scope_type, currency_policy, status, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{priceListId}', '{fixture.EntityA}', 'PL-POS-C4', 'POS Retail Price List 4', 'Selling', 'EGP', 'SingleLegalEntity', 'ExactCurrency', 'Active', now(), now(), 1);

            insert into foundation_pricing.price_list_version (tenant_id, id, price_list_id, version_no, status, effective_from, created_by, created_at, version)
            values ('{fixture.Tenant.Value}', '{priceListVersionId}', '{priceListId}', 1, 'Draft', CURRENT_DATE, '{fixture.IdentityId.Value}', now(), 1);

            insert into foundation_pricing.price_entry (tenant_id, id, price_list_version_id, variant_id, uom_id, min_quantity, unit_price, status, version, created_at)
            values ('{fixture.Tenant.Value}', '{Guid.CreateVersion7()}', '{priceListVersionId}', '{variantId}', '{uomId}', 0, 40.00, 'Active', 1, now());

            update foundation_pricing.price_list_version set status = 'Active', activated_at = now() where id = '{priceListVersionId}';

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupPosDataSql);

        // Initialize Managed Ledger for Entity A to support POS cash posting
        var initLedgerRes = await fixture.PostAsync(client, $"/api/v1/ledger/legal-entities/{fixture.EntityA}/managed-setup", new
        {
            templateCode = "development-core",
            mode = "Managed"
        });
        Assert.True(initLedgerRes.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);

        var createRegRes = await fixture.PostAsync(client, "/api/v1/pos/registers", new
        {
            legalEntityId = fixture.EntityA,
            branchId = fixture.BranchA1,
            code = "REG_C4_01",
            name = "Register Case 4",
            currencyCode = "EGP",
            offlineEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, createRegRes.StatusCode);
        var registerId = (await createRegRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var regTermRes = await fixture.PostAsync(client, $"/api/v1/pos/registers/{registerId}/terminals", new
        {
            registerId,
            deviceIdentity = "TERM_C4_01",
            displayName = "Terminal C4"
        });
        Assert.Equal(HttpStatusCode.Created, regTermRes.StatusCode);
        var terminalId = (await regTermRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var openSessionRes = await fixture.PostAsync(client, $"/api/v1/pos/legal-entities/{fixture.EntityA}/sessions", new
        {
            registerId,
            terminalId,
            cashierUserId = fixture.IdentityId.Value,
            businessDate = DateOnly.FromDateTime(DateTime.UtcNow),
            openingFloat = 100.00m,
            currencyCode = "EGP"
        });
        Assert.Equal(HttpStatusCode.Created, openSessionRes.StatusCode);
        var sessionId = (await openSessionRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var createCartRes = await fixture.PostAsync(client, "/api/v1/pos/carts", new { sessionId, currencyCode = "EGP" });
        Assert.Equal(HttpStatusCode.Created, createCartRes.StatusCode);
        var cartId = (await createCartRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var addLineRes = await fixture.PostAsync(client, $"/api/v1/pos/carts/{cartId}/lines", new
        {
            variantId,
            description = "POS Retail Item C4",
            uomCode = "EA",
            quantity = 1m,
            unitPrice = 40m,
            taxAmount = 0m,
            discountAmount = 0m,
            expectedVersion = 1,
            legalEntityId = fixture.EntityA,
            productTemplateId = templateId,
            unitOfMeasureId = uomId,
            priceListId = priceListId
        });
        Assert.Equal(HttpStatusCode.Created, addLineRes.StatusCode);

        var checkoutRes = await fixture.PostAsync(client, "/api/v1/pos/checkout", new
        {
            cartId,
            idempotencyKey = $"chk-{cartId:N}",
            tenders = new[] { new { method = "Cash", amount = 40.00m, paymentAccountId = paymentAccountId } }
        });
        Assert.Equal(HttpStatusCode.Accepted, checkoutRes.StatusCode);
        var checkoutDoc = await checkoutRes.Content.ReadFromJsonAsync<JsonElement>();
        var checkoutId = checkoutDoc.GetProperty("checkoutId").GetGuid();

        // 2. Execute Recovery Call 1
        var rec1 = await fixture.PostAsync(client, $"/api/v1/pos/checkouts/{checkoutId}/recover", new { });
        Assert.True(rec1.StatusCode is HttpStatusCode.OK or HttpStatusCode.Accepted);

        // 3. Execute Recovery Call 2 (Idempotent Retry)
        var rec2 = await fixture.PostAsync(client, $"/api/v1/pos/checkouts/{checkoutId}/recover", new { });
        Assert.True(rec2.StatusCode is HttpStatusCode.OK or HttpStatusCode.Accepted);

        // 4. Assert PostgreSQL Invariant Proof: Zero Duplicate Sales, Tenders, or Cash Movements
        await using var adminConn = new NpgsqlConnection(fixture.AdminConnectionString);
        await adminConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_sale where tenant_id = '{fixture.Tenant.Value}' and checkout_id = '{checkoutId}'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_tender where tenant_id = '{fixture.Tenant.Value}' and checkout_id = '{checkoutId}' and method = 'Cash'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select count(*) from business_pos.pos_cash_movement where tenant_id = '{fixture.Tenant.Value}' and source_ref = '{checkoutId}' and movement_type = 'Sale'", adminConn))
        {
            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
            Assert.Equal(1L, count);
        }

        await using (var cmd = new NpgsqlCommand($"select expected_cash from business_pos.pos_session where tenant_id = '{fixture.Tenant.Value}' and id = '{sessionId}'", adminConn))
        {
            var expectedCash = (decimal)(await cmd.ExecuteScalarAsync() ?? 0m);
            Assert.Equal(140.00m, expectedCash); // 100 float + exactly 40 cash sale once
        }
    }

    [Fact]
    public async Task Sales_ServerSidePagination_MultiPageBoundaryAndTenantIsolation()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var customerId = Guid.CreateVersion7();
        var setupCustomerSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into foundation_directory.party (tenant_id, id, party_type, status, display_name, display_name_normalized, created_by, updated_by, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{customerId}', 'Organization', 'Active', 'Pagination Test Customer', 'PAGINATION TEST CUSTOMER', '{fixture.IdentityId.Value}', '{fixture.IdentityId.Value}', now(), now(), 1);

            insert into foundation_directory.party_role (tenant_id, party_id, role_code, status, created_by, created_at, updated_at, version, active_from)
            values ('{fixture.Tenant.Value}', '{customerId}', 'Customer', 'Active', '{fixture.IdentityId.Value}', now(), now(), 1, CURRENT_DATE);

            insert into foundation_directory.party_visibility (tenant_id, party_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{customerId}', 'TenantWide', '{Guid.CreateVersion7()}');

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupCustomerSql);

        await fixture.PutAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/customer-profiles/{customerId}", new
        {
            legalEntityId = fixture.EntityA,
            partyId = customerId,
            customerPoRequired = false
        });

        // 1. Create 5 Quotations on Entity A
        var entityAQuoteIds = new List<Guid>();
        for (var i = 1; i <= 5; i++)
        {
            var res = await fixture.PostAsync(client, $"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations", new
            {
                legalEntityId = fixture.EntityA,
                branchId = fixture.BranchA1,
                partyId = customerId,
                currencyCode = "EGP",
                quoteDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMinutes(-i)),
                validUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
                lines = new[] { new { description = $"Pagination Quotation Item {i}", unitCode = "EA", quantity = 1m, unitPrice = 100m * i } }
            });
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
            var quoteId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetGuid();
            entityAQuoteIds.Add(quoteId);
        }

        // 2. Create 1 Quotation on Entity B (direct DB insertion to isolate entity ownership without Operator A membership)
        var entityBQuoteId = Guid.CreateVersion7();
        await fixture.ExecuteAdminSqlAsync($@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            insert into business_sales.quotation (tenant_id, id, legal_entity_id, branch_id, number, party_id, quote_date, valid_until, currency_code, state, current_revision_number, version, created_by, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{entityBQuoteId}', '{fixture.EntityB}', null, 'QT-PAGE-B-01', '{customerId}', CURRENT_DATE, CURRENT_DATE + interval '30 days', 'EGP', 'Draft', 1, 1, '{fixture.IdentityId.Value}', now(), now());
            reset app.tenant_id;
            reset role;
        ");

        // 3. Page 1 (pageSize = 3) on Entity A
        var page1Res = await client.GetAsync($"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations?page=1&pageSize=3");
        Assert.Equal(HttpStatusCode.OK, page1Res.StatusCode);
        var page1Doc = await page1Res.Content.ReadFromJsonAsync<JsonElement>();
        var page1Items = page1Doc.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        var totalCount = page1Doc.GetProperty("totalCount").GetInt32();
        Assert.Equal(3, page1Items.Count);
        Assert.Equal(5, totalCount);

        // 4. Page 2 (pageSize = 3) on Entity A
        var page2Res = await client.GetAsync($"/api/v1/sales/legal-entities/{fixture.EntityA}/quotations?page=2&pageSize=3");
        Assert.Equal(HttpStatusCode.OK, page2Res.StatusCode);
        var page2Doc = await page2Res.Content.ReadFromJsonAsync<JsonElement>();
        var page2Items = page2Doc.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(2, page2Items.Count);

        // 5. Assert Disjoint Items Across Pages (Stable Ordering, No Overlap)
        var overlap = page1Items.Intersect(page2Items).ToList();
        Assert.Empty(overlap);

        // 6. Assert Legal Entity Isolation (Entity B quotation must NOT appear in Entity A)
        Assert.DoesNotContain(entityBQuoteId, page1Items);
        Assert.DoesNotContain(entityBQuoteId, page2Items);
    }

    [Fact]
    public async Task Purchasing_ServerSidePagination_MultiPageBoundaryAndTenantIsolation()
    {
        await using var fixture = await NavSecurityFixture.CreateAsync(useDedicatedDb: true);
        using var client = fixture.CreateClient();
        await fixture.LoginAsync(client);

        var supplierId = Guid.CreateVersion7();
        var setupSupplierSql = $@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';

            insert into foundation_directory.party (tenant_id, id, party_type, status, display_name, display_name_normalized, created_by, updated_by, created_at, updated_at, version)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'Organization', 'Active', 'Pagination Supplier', 'PAGINATION SUPPLIER', '{fixture.IdentityId.Value}', '{fixture.IdentityId.Value}', now(), now(), 1);

            insert into foundation_directory.party_role (tenant_id, party_id, role_code, status, created_by, created_at, updated_at, version, active_from)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'Supplier', 'Active', '{fixture.IdentityId.Value}', now(), now(), 1, CURRENT_DATE);

            insert into foundation_directory.party_visibility (tenant_id, party_id, scope_type, visibility_id)
            values ('{fixture.Tenant.Value}', '{supplierId}', 'TenantWide', '{Guid.CreateVersion7()}');

            reset app.tenant_id;
            reset role;
        ";
        await fixture.ExecuteAdminSqlAsync(setupSupplierSql);

        await fixture.PutAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/suppliers/{supplierId}/profile", new
        {
            legalEntityId = fixture.EntityA,
            supplierPartyId = supplierId,
            supplierCode = "SUP-PAGE-01",
            defaultCurrencyCode = "EGP",
            supplierReferenceRequired = false
        });

        await fixture.PutAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityB}/suppliers/{supplierId}/profile", new
        {
            legalEntityId = fixture.EntityB,
            supplierPartyId = supplierId,
            supplierCode = "SUP-PAGE-01-B",
            defaultCurrencyCode = "EGP",
            supplierReferenceRequired = false
        });

        // 1. Create 5 Purchase Orders on Entity A
        var entityAPoIds = new List<Guid>();
        for (var i = 1; i <= 5; i++)
        {
            var res = await fixture.PostAsync(client, $"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders", new
            {
                legalEntityId = fixture.EntityA,
                branchId = fixture.BranchA1,
                supplierPartyId = supplierId,
                currencyCode = "EGP",
                orderDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMinutes(-i)),
                approvalRequired = false,
                lines = new[] { new { description = $"PO Pagination Line {i}", unitCode = "EA", quantity = 1m * i, unitPrice = 50m, priceOverrideReason = "Bulk procurement rate" } }
            });
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
            var poId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetGuid();
            entityAPoIds.Add(poId);
        }

        // 2. Create 1 Purchase Order on Entity B (direct DB insertion to isolate entity ownership without Operator A membership)
        var entityBPoId = Guid.CreateVersion7();
        await fixture.ExecuteAdminSqlAsync($@"
            set role erp_owner;
            set app.tenant_id = '{fixture.Tenant.Value}';
            insert into business_purchasing.purchase_order (tenant_id, legal_entity_id, id, branch_id, supplier_party_id, currency_code, order_date, state, approval_state, receipt_state, invoicing_state, matching_state, net_total, tax_total, gross_total, created_by, row_version, created_at, updated_at)
            values ('{fixture.Tenant.Value}', '{fixture.EntityB}', '{entityBPoId}', null, '{supplierId}', 'EGP', CURRENT_DATE, 'Draft', 'NotRequired', 'NotReceived', 'NotInvoiced', 'NotRequired', 250.00, 0, 250.00, '{fixture.IdentityId.Value}', 1, now(), now());
            reset app.tenant_id;
            reset role;
        ");

        // 3. Page 1 (pageSize = 3) on Entity A
        var page1Res = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders?page=1&pageSize=3");
        Assert.Equal(HttpStatusCode.OK, page1Res.StatusCode);
        var page1Doc = await page1Res.Content.ReadFromJsonAsync<JsonElement>();
        var page1Items = page1Doc.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        var totalCount = page1Doc.GetProperty("totalCount").GetInt32();
        Assert.Equal(3, page1Items.Count);
        Assert.Equal(5, totalCount);

        // 4. Page 2 (pageSize = 3) on Entity A
        var page2Res = await client.GetAsync($"/api/v1/purchasing/legal-entities/{fixture.EntityA}/purchase-orders?page=2&pageSize=3");
        Assert.Equal(HttpStatusCode.OK, page2Res.StatusCode);
        var page2Doc = await page2Res.Content.ReadFromJsonAsync<JsonElement>();
        var page2Items = page2Doc.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(2, page2Items.Count);

        // 5. Assert Disjoint Items Across Pages (Stable Ordering, Zero Overlap)
        var overlap = page1Items.Intersect(page2Items).ToList();
        Assert.Empty(overlap);

        // 6. Assert Legal Entity Isolation
        Assert.DoesNotContain(entityBPoId, page1Items);
        Assert.DoesNotContain(entityBPoId, page2Items);
    }

    // -------------------------------------------------------------------------
    // TEST FIXTURE (Isolated, Non-Destructive, Preconfigured Credentials)
    // -------------------------------------------------------------------------

    [SuppressMessage("Performance", "CA1822:Mark members as static")]
    private sealed class NavSecurityFixture : IAsyncDisposable
    {
        public TenantId Tenant { get; }
        public IdentityId IdentityId { get; }
        public MembershipId MembershipId { get; }
        public Guid EntityA { get; }
        public Guid EntityB { get; }
        public Guid BranchA1 { get; }
        public Guid BranchA2 { get; }
        public string Email { get; }
        public string Password { get; } = "NavSecurityPassword123!";
        public string AdminConnectionString => _adminConn;
        private readonly string _adminConn;
        private readonly string _appConn;
        private readonly string? _dedicatedDbName;
        private WebApplicationFactory<Program> _factory;

        private NavSecurityFixture(string adminConn, string appConn, string? dedicatedDbName, string email, TenantId tenant, IdentityId identityId, MembershipId membershipId, Guid entityA, Guid entityB, Guid branchA1, Guid branchA2)
        {
            _adminConn = adminConn;
            _appConn = appConn;
            _dedicatedDbName = dedicatedDbName;
            Email = email;
            Tenant = tenant;
            IdentityId = identityId;
            MembershipId = membershipId;
            EntityA = entityA;
            EntityB = entityB;
            BranchA1 = branchA1;
            BranchA2 = branchA2;
            _factory = CreateFactory(appConn);
        }

        private static WebApplicationFactory<Program> CreateFactory(string appConn) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development")
                .UseSetting("TODIR_DATABASE_CONNECTION", appConn)
                .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", Encoding.UTF8.GetString(EntitlementTestKey))
                .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));

        public static async Task<NavSecurityFixture> CreateAsync(bool useDedicatedDb = false)
        {
            var baseAdminConn = GetAdminConnectionString();
            string adminConn;
            string appConn;
            string? dedicatedDbName = null;

            if (useDedicatedDb)
            {
                dedicatedDbName = $"todir_nav_test_{Guid.CreateVersion7():N}";
                var baseAdminBuilder = new NpgsqlConnectionStringBuilder(baseAdminConn);
                var templateDb = baseAdminBuilder.Database ?? "todir_nav_acceptance";

                NpgsqlConnection.ClearAllPools();
                var maintenanceConn = new NpgsqlConnectionStringBuilder(baseAdminConn) { Database = "postgres" }.ConnectionString;
                await using (var conn = new NpgsqlConnection(maintenanceConn))
                {
                    await conn.OpenAsync();
                    await using var termCmd = new NpgsqlCommand($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{templateDb}' AND pid <> pg_backend_pid();", conn);
                    await termCmd.ExecuteNonQueryAsync();
                    await using var cmd = new NpgsqlCommand($"CREATE DATABASE {dedicatedDbName} TEMPLATE {templateDb};", conn);
                    await cmd.ExecuteNonQueryAsync();
                }

                adminConn = new NpgsqlConnectionStringBuilder(baseAdminConn) { Database = dedicatedDbName }.ConnectionString;
                var baseAppConn = GetAppConnectionString(baseAdminConn);
                appConn = new NpgsqlConnectionStringBuilder(baseAppConn) { Database = dedicatedDbName }.ConnectionString;
            }
            else
            {
                adminConn = baseAdminConn;
                appConn = GetAppConnectionString(adminConn);
            }

            var tenant = TenantId.New();
            var identityId = IdentityId.New();
            var membershipId = MembershipId.New();
            var entityA = Guid.CreateVersion7();
            var entityB = Guid.CreateVersion7();
            var branchA1 = Guid.CreateVersion7();
            var branchA2 = Guid.CreateVersion7();

            var roleOperatorA = Guid.CreateVersion7();
            var roleBranchA1Only = Guid.CreateVersion7();

            var email = $"nav-sec-{identityId.Value:N}@sec-nav-{tenant.Value:N}.local";
            var password = "NavSecurityPassword123!";
            var passwordHash = IdentityConventions.HashPassword(password);

            var fixture = new NavSecurityFixture(adminConn, appConn, dedicatedDbName, email, tenant, identityId, membershipId, entityA, entityB, branchA1, branchA2);

            var entitlementIssuedAt = DateTimeOffset.UtcNow;
            entitlementIssuedAt = new DateTimeOffset(entitlementIssuedAt.Ticks - entitlementIssuedAt.Ticks % 10, TimeSpan.Zero);
            var entitlementValidUntil = entitlementIssuedAt.AddDays(30);
            var entitledModules = new[] { "banking", "crm", "inventory", "accounting", "sales", "purchasing", "pos", "catalog", "pricing", "payments", "invoicing", "subledger", "tax", "quality" };
            var entitlementSignature = SignEntitlement(fixture.Tenant, 1, entitlementIssuedAt, entitlementValidUntil,
                entitledModules, [], new Dictionary<string, long>());

            var setupSql = $@"
                set role erp_owner;
                set app.tenant_id = '{fixture.Tenant.Value}';

                insert into platform.tenant (id, slug, display_name, status, login_domain, normalized_login_domain, created_at, version)
                values ('{fixture.Tenant.Value}', 'sec-nav-{fixture.Tenant.Value:N}', 'Nav Sec Tenant', 'Active', 'sec-nav-{fixture.Tenant.Value:N}.local', 'sec-nav-{fixture.Tenant.Value:N}.local', now(), 1);

                insert into platform.legal_entity (id, tenant_id, code, legal_name, country_code, base_currency_code, timezone, locale, status, created_at, version)
                values
                    ('{fixture.EntityA}', '{fixture.Tenant.Value}', 'NAV_A', 'Nav Entity A', 'EG', 'EGP', 'Africa/Cairo', 'ar-EG', 'Active', now(), 1),
                    ('{fixture.EntityB}', '{fixture.Tenant.Value}', 'NAV_B', 'Nav Entity B', 'EG', 'EGP', 'Africa/Cairo', 'ar-EG', 'Active', now(), 1);

                insert into platform.branch (id, tenant_id, legal_entity_id, code, name, status, created_at, version)
                values
                    ('{fixture.BranchA1}', '{fixture.Tenant.Value}', '{fixture.EntityA}', 'BR_A1', 'Branch A1', 'Active', now(), 1),
                    ('{fixture.BranchA2}', '{fixture.Tenant.Value}', '{fixture.EntityA}', 'BR_A2', 'Branch A2', 'Active', now(), 1);

                insert into platform.identity (id, tenant_id, email, normalized_email, login_prefix, name, email_verified, password_hash, status, created_at, security_stamp, version)
                values ('{fixture.IdentityId.Value}', '{fixture.Tenant.Value}', '{email}', '{email.ToUpperInvariant()}', 'nav-sec-{fixture.IdentityId.Value:N}', 'Nav Sec User', true, '{passwordHash}', 'Active', now(), '{Guid.CreateVersion7()}', 1);

                insert into platform.membership (id, tenant_id, identity_id, display_name, status, created_at, version)
                values ('{fixture.MembershipId.Value}', '{fixture.Tenant.Value}', '{fixture.IdentityId.Value}', 'Nav Sec Member', 'Active', now(), 1);

                insert into platform.role (id, tenant_id, code, name, is_system_template, is_active, version)
                values
                    ('{roleOperatorA}', '{fixture.Tenant.Value}', 'operator-a', 'Operator A Full', false, true, 1),
                    ('{roleBranchA1Only}', '{fixture.Tenant.Value}', 'branch-a1-role', 'Branch A1 Scoped', false, true, 1);

                insert into platform.role_permission (tenant_id, role_id, permission_code)
                values
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'inventory.warehouse.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'inventory.receipt.confirm'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'ledger.configuration.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'ledger.account.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'ledger.account.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'crm.lead.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'crm.lead.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'banking.accounts.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'banking.accounts.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'accounting.statement.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'accounting.statement.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.customer_profile.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.quotation.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.quotation.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.quotation.edit'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.quotation.open'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.quotation.accept'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.acceptance.record'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.quotation.convert_order'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.order.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.order.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.order.edit'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.order.confirm'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.price_override'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'sales.history.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.settings.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.po.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.po.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.po.edit'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.po.approve'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.receipt.request'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.invoice.create_from_po'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.match.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.match.override'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.supplier_profile.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.price.override'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.price.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'purchasing.history.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'quality.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'quality.disposition.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'invoicing.supplier_invoice.finalize'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'invoicing.supplier_invoice.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'invoicing.supplier_invoice.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'invoicing.price_override'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.register.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.register.read'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.session.open'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.session.close'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.cart.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.checkout.create'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.cash.manage'),
                    ('{fixture.Tenant.Value}', '{roleOperatorA}', 'pos.report.read'),
                    ('{fixture.Tenant.Value}', '{roleBranchA1Only}', 'inventory.stock.read');

                insert into platform.membership_role_assignment (tenant_id, membership_id, role_id, scope_type, scope_id)
                values
                    ('{fixture.Tenant.Value}', '{fixture.MembershipId.Value}', '{roleOperatorA}', 'LegalEntity', '{fixture.EntityA}'),
                    ('{fixture.Tenant.Value}', '{fixture.MembershipId.Value}', '{roleBranchA1Only}', 'Branch', '{fixture.BranchA1}');

                insert into platform.entitlement_snapshot (tenant_id, snapshot_version, issued_at, valid_until, key_id, modules, features, limits, scopes, signature)
                values ('{fixture.Tenant.Value}', 1, '{entitlementIssuedAt:O}', '{entitlementValidUntil:O}', 'current', '{JsonSerializer.Serialize(entitledModules)}'::jsonb, '[]'::jsonb, '{{}}'::jsonb, '[]'::jsonb, '{entitlementSignature}');

                insert into platform.module_instance (id, tenant_id, module_id, scope_type, scope_id, status, manifest_version, version)
                values
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'banking', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'crm', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'inventory', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'accounting', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'ledger', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'sales', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'purchasing', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'pos', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'catalog', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'pricing', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'payments', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'invoicing', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'subledger', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'tax', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'quality', 'tenant', null, 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'banking', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'crm', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'inventory', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'accounting', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'ledger', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'sales', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'purchasing', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'pos', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'catalog', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'pricing', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'payments', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'invoicing', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'subledger', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'tax', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1),
                    ('{Guid.CreateVersion7()}', '{fixture.Tenant.Value}', 'quality', 'legal_entity', '{fixture.EntityA}', 'Active', '1.0.0', 1);


                reset app.tenant_id;
                reset role;
            ";

            await fixture.ExecuteAdminSqlAsync(setupSql);
            return fixture;
        }

        public HttpClient CreateClient() =>
            _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
                HandleCookies = true
            });

        public T GetRequiredService<T>() where T : notnull =>
            _factory.Services.GetRequiredService<T>();

        public void RestartHost()
        {
            _factory.Dispose();
            _factory = CreateFactory(_appConn);
        }

        public async Task<Guid> PrepareActivationAsync(string moduleId, bool includeDependencies)
        {
            if (includeDependencies)
            {
                await ExecuteAdminSqlAsync($"""
                    set role erp_owner;
                    set app.tenant_id = '{Tenant.Value}';
                    insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version)
                    values ('{Guid.CreateVersion7()}','{Tenant.Value}','platform-kernel','tenant',null,'Active','1.0.0',1),
                           ('{Guid.CreateVersion7()}','{Tenant.Value}','finbase','tenant',null,'Active','1.0.0',1);
                    reset app.tenant_id;
                    reset role;
                    """);
            }

            var instanceId = Guid.CreateVersion7();
            await ExecuteAdminSqlAsync($"""
                set role erp_owner;
                set app.tenant_id = '{Tenant.Value}';
                delete from platform.module_instance where tenant_id='{Tenant.Value}' and module_id='{moduleId}' and scope_type='legal_entity' and scope_id='{EntityA}';
                update platform.module_instance set status='Requested',version=version+1
                    where tenant_id='{Tenant.Value}' and module_id='{moduleId}' and scope_type='tenant';
                insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version)
                select '{instanceId}','{Tenant.Value}','{moduleId}','tenant',null,'Requested','1.0.0',1
                where not exists(select 1 from platform.module_instance where tenant_id='{Tenant.Value}' and module_id='{moduleId}' and scope_type='tenant');
                reset app.tenant_id;
                reset role;
                """);
            var actualId = await ScalarTextAsync("select id::text from platform.module_instance where tenant_id=$1 and module_id=$2 and scope_type='tenant'", Tenant.Value, moduleId);
            return Guid.Parse(actualId ?? throw new InvalidOperationException($"Missing tenant module instance: {moduleId}"));
        }

        public Task GrantTenantPermissionAsync(string permission) => ExecuteAdminSqlAsync($"""
            set role erp_owner;
            set app.tenant_id = '{Tenant.Value}';
            insert into platform.role_permission(tenant_id,role_id,permission_code)
            select '{Tenant.Value}',id,'{permission}' from platform.role where tenant_id='{Tenant.Value}' and code='operator-a'
            on conflict do nothing;
            insert into platform.membership_role_assignment(tenant_id,membership_id,role_id,scope_type,scope_id)
            select '{Tenant.Value}','{MembershipId.Value}',r.id,'Tenant',null from platform.role r
            where r.tenant_id='{Tenant.Value}' and r.code='operator-a'
              and not exists(select 1 from platform.membership_role_assignment a where a.tenant_id='{Tenant.Value}' and a.membership_id='{MembershipId.Value}' and a.role_id=r.id and a.scope_type='Tenant');
            reset app.tenant_id;
            reset role;
            """);

        public async Task StepUpAsync(HttpClient client, string secretBase32)
        {
            var response = await PostAsync(client, "/api/v1/auth/mfa/step-up", new { code = Totp(secretBase32, DateTimeOffset.UtcNow) });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        public async Task ReplaceEntitlementAsync(long version, IReadOnlyCollection<string> modules)
        {
            var issued = DateTimeOffset.UtcNow;
            issued = new DateTimeOffset(issued.Ticks - issued.Ticks % 10, TimeSpan.Zero);
            var validUntil = issued.AddDays(30);
            var signature = SignEntitlement(Tenant, version, issued, validUntil, modules, [], new Dictionary<string, long>());
            var moduleJson = JsonSerializer.Serialize(modules);
            await ExecuteAdminSqlAsync($"""
                set role erp_owner;
                set app.tenant_id = '{Tenant.Value}';
                insert into platform.entitlement_snapshot(tenant_id,snapshot_version,issued_at,valid_until,key_id,modules,features,limits,scopes,signature)
                values('{Tenant.Value}',{version},'{issued:O}','{validUntil:O}','current','{moduleJson}'::jsonb,'[]'::jsonb,jsonb_build_object(),'[]'::jsonb,'{signature}');
                reset app.tenant_id;
                reset role;
                """);
        }

        public async Task<long> ScalarAsync(string sql, params object[] parameters)
        {
            await using var connection = new NpgsqlConnection(_adminConn);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter);
            return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        }

        public async Task<string?> ScalarTextAsync(string sql, params object[] parameters)
        {
            await using var connection = new NpgsqlConnection(_adminConn);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter);
            return await command.ExecuteScalarAsync() as string;
        }

        public async Task LoginAsync(HttpClient client)
        {
            var response = await PostAsync(client, "/api/v1/auth/login", new { email = Email, password = Password });
            if (response.StatusCode != HttpStatusCode.OK)
            {
                var body = await response.Content.ReadAsStringAsync();
                throw new InvalidOperationException($"Login failed with {response.StatusCode}: {body}");
            }
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        public async Task LoginWithMfaAsync(HttpClient client, string secretBase32)
        {
            var response = await PostAsync(client, "/api/v1/auth/login", new { email = Email, password = Password });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var challenge = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("VerifyMfa", challenge.GetProperty("state").GetString());
            var verified = await PostAsync(client, "/api/v1/auth/mfa/verify", new
            {
                challengeToken = challenge.GetProperty("challengeToken").GetString(),
                code = Totp(secretBase32, DateTimeOffset.UtcNow)
            });
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
            var authenticated = await verified.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(authenticated.GetProperty("authenticated").GetBoolean());
        }

        public async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object? body, string? idempotencyKey = null)
        {
            var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
            Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
            var csrf = await csrfResponse.Content.ReadFromJsonAsync<CsrfResponse>();
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body ?? new { }) };
            request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                request.Headers.Add("Idempotency-Key", idempotencyKey);
            }
            return await client.SendAsync(request);
        }

        public async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, object? body)
        {
            var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
            Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
            var csrf = await csrfResponse.Content.ReadFromJsonAsync<CsrfResponse>();
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body ?? new { }) };
            request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
            return await client.SendAsync(request);
        }

        public async Task ExecuteAdminSqlAsync(string sql)
        {
            await using var admin = new NpgsqlConnection(_adminConn);
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand(sql, admin);
            await command.ExecuteNonQueryAsync();
        }

        public async Task ExecuteAdminSqlFileAsync(string path)
        {
            await ExecuteAdminSqlAsync(await File.ReadAllTextAsync(path));
        }

        public async ValueTask DisposeAsync()
        {
            _factory.Dispose();

            if (!string.IsNullOrWhiteSpace(_dedicatedDbName))
            {
                var maintenanceConn = new NpgsqlConnectionStringBuilder(_adminConn) { Database = "postgres" }.ConnectionString;
                await using var conn = new NpgsqlConnection(maintenanceConn);
                await conn.OpenAsync();
                await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_dedicatedDbName} WITH (FORCE);", conn);
                await cmd.ExecuteNonQueryAsync();
                return;
            }

            // The disposable acceptance runner destroys this entire database after
            // the callback, so tenant-level DELETE cleanup would only duplicate work
            // and can conflict with intentionally immutable Ledger history.
            if (string.Equals(Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_DISPOSABLE"), "true", StringComparison.OrdinalIgnoreCase))
                return;

            var cleanupSql = $@"
                set app.tenant_id = '{Tenant.Value}';

                -- Platform messaging & audit child records first
                delete from platform.notification_delivery where tenant_id = '{Tenant.Value}';
                delete from platform.notification where tenant_id = '{Tenant.Value}';
                delete from platform.audit_entry where tenant_id = '{Tenant.Value}';
                delete from platform.outbox_message where tenant_id = '{Tenant.Value}';
                delete from platform.inbox_message where tenant_id = '{Tenant.Value}';

                -- POS child tables
                delete from business_pos.pos_tender where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_sale_line where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_sale where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_checkout where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_cart_line where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_cart where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_cash_movement where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_session where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_terminal where tenant_id = '{Tenant.Value}';
                delete from business_pos.pos_register where tenant_id = '{Tenant.Value}';

                -- Invoicing child tables
                delete from business_invoicing.invoice_line where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_party_snapshot where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_address_snapshot where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_payment_schedule where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_charge where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_attachment where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_relationship where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_issued_artifact where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_finalization_record where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_number_reference where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_list_projection where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice_compliance_snapshot where tenant_id = '{Tenant.Value}';
                delete from business_invoicing.invoice where tenant_id = '{Tenant.Value}';

                -- Sales child tables
                delete from business_sales.sales_credit_decision where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_order_reservation where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_reservation_consumption where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_fulfillment where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_document_state_history where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_conversion_link where tenant_id = '{Tenant.Value}';
                delete from business_sales.quotation_acceptance where tenant_id = '{Tenant.Value}';
                delete from business_sales.quotation_revision_line where tenant_id = '{Tenant.Value}';
                delete from business_sales.quotation_revision where tenant_id = '{Tenant.Value}';
                delete from business_sales.quotation where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_order_line where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_order where tenant_id = '{Tenant.Value}';
                delete from business_sales.sales_customer_profile where tenant_id = '{Tenant.Value}';

                -- Purchasing child tables
                delete from business_purchasing.purchase_order_match_result where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_receipt_link where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_invoice_link where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_amendment where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_approval where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_exception where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_state_history where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_workflow where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_list_projection where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.supplier_return_request where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order_line where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_order where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.supplier_purchase_profile where tenant_id = '{Tenant.Value}';
                delete from business_purchasing.purchase_settings where tenant_id = '{Tenant.Value}';

                -- Banking child tables
                delete from finance_banking.treasury_account_balance_pocket where tenant_id = '{Tenant.Value}';
                delete from finance_banking.bank_account_profile where tenant_id = '{Tenant.Value}';
                delete from finance_banking.cash_account_profile where tenant_id = '{Tenant.Value}';
                delete from finance_banking.digital_wallet_profile where tenant_id = '{Tenant.Value}';
                delete from finance_banking.settlement_account_profile where tenant_id = '{Tenant.Value}';
                delete from finance_banking.treasury_account_change_request where tenant_id = '{Tenant.Value}';
                delete from finance_banking.treasury_account_connection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.external_statement_line where tenant_id = '{Tenant.Value}';
                delete from finance_banking.external_statement where tenant_id = '{Tenant.Value}';
                delete from finance_banking.statement_import_batch where tenant_id = '{Tenant.Value}';
                delete from finance_banking.reconciliation_session where tenant_id = '{Tenant.Value}';
                delete from finance_banking.cash_count where tenant_id = '{Tenant.Value}';
                delete from finance_banking.cash_custodian_history where tenant_id = '{Tenant.Value}';
                delete from finance_banking.cash_position_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.cash_forecast_item where tenant_id = '{Tenant.Value}';
                delete from finance_banking.external_feed_transaction where tenant_id = '{Tenant.Value}';
                delete from finance_banking.treasury_activity_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.treasury_account_balance_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.transfer_reconciliation_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.settlement_account_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.cash_forecast_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.opening_reconciliation where tenant_id = '{Tenant.Value}';
                delete from finance_banking.pos_cash_settlement_projection where tenant_id = '{Tenant.Value}';
                delete from finance_banking.provider_settlement_projection where tenant_id = '{Tenant.Value}';
                delete from finance_payments.payment_method_config where tenant_id = '{Tenant.Value}';
                delete from finance_payments.payment where tenant_id = '{Tenant.Value}';
                delete from finance_payments.payment_account where tenant_id = '{Tenant.Value}';
                delete from finance_banking.treasury_account where tenant_id = '{Tenant.Value}';

                -- Accounting child tables
                delete from business_accounting.financial_statement_line where tenant_id = '{Tenant.Value}';
                delete from business_accounting.financial_statement_version where tenant_id = '{Tenant.Value}';
                delete from business_accounting.financial_statement_definition where tenant_id = '{Tenant.Value}';

                -- CRM, Ledger, Inventory child tables
                delete from business_crm.lead where tenant_id = '{Tenant.Value}';
                delete from finance_ledger.account_period_balance where tenant_id = '{Tenant.Value}';
                delete from finance_ledger.opening_balance_line where tenant_id = '{Tenant.Value}';
                delete from finance_ledger.general_journal_draft_line where tenant_id = '{Tenant.Value}';
                delete from finance_ledger.account_mapping_version where tenant_id = '{Tenant.Value}';
                delete from finance_ledger.journal_entry_line where tenant_id = '{Tenant.Value}';
                delete from finance_ledger.account where tenant_id = '{Tenant.Value}';

                delete from business_inventory.location where tenant_id = '{Tenant.Value}';
                delete from business_inventory.product_inventory_profile where tenant_id = '{Tenant.Value}';
                delete from business_inventory.reservation where tenant_id = '{Tenant.Value}';
                delete from business_inventory.inventory_transfer where tenant_id = '{Tenant.Value}';
                delete from business_inventory.physical_count where tenant_id = '{Tenant.Value}';
                delete from business_inventory.warehouse where tenant_id = '{Tenant.Value}';

                -- Catalog, Pricing, Directory child tables
                delete from foundation_pricing.price_entry where tenant_id = '{Tenant.Value}';
                delete from foundation_pricing.price_list_version where tenant_id = '{Tenant.Value}';
                delete from foundation_pricing.price_list where tenant_id = '{Tenant.Value}';
                delete from foundation_catalog.product_visibility where tenant_id = '{Tenant.Value}';
                delete from foundation_catalog.product_uom where tenant_id = '{Tenant.Value}';
                delete from foundation_catalog.catalog_search_projection where tenant_id = '{Tenant.Value}';
                delete from foundation_catalog.product_variant where tenant_id = '{Tenant.Value}';
                delete from foundation_catalog.product_template where tenant_id = '{Tenant.Value}';
                delete from foundation_catalog.uom where tenant_id = '{Tenant.Value}';
                delete from foundation_directory.party_visibility where tenant_id = '{Tenant.Value}';
                delete from foundation_directory.party_role where tenant_id = '{Tenant.Value}';
                delete from foundation_directory.party where tenant_id = '{Tenant.Value}';

                -- W1 profile operations and owner-owned draft records
                delete from platform.industry_profile_apply_step where tenant_id = '{Tenant.Value}';
                delete from platform.industry_profile_selection where tenant_id = '{Tenant.Value}';
                delete from platform.industry_profile_apply where tenant_id = '{Tenant.Value}';
                delete from business_construction.construction_site_operation where tenant_id = '{Tenant.Value}';
                delete from business_construction.construction_site where tenant_id = '{Tenant.Value}';
                delete from business_real_estate.development_identity_operation where tenant_id = '{Tenant.Value}';
                delete from business_real_estate.development_identity where tenant_id = '{Tenant.Value}';
                delete from business_projects.project where tenant_id = '{Tenant.Value}';

                -- Platform kernel tables
                delete from platform.module_operation where tenant_id = '{Tenant.Value}';
                delete from platform.entitlement_snapshot where tenant_id = '{Tenant.Value}';
                delete from platform.module_instance where tenant_id = '{Tenant.Value}';
                delete from platform.membership_role_assignment where tenant_id = '{Tenant.Value}';
                delete from platform.role_permission where tenant_id = '{Tenant.Value}';
                delete from platform.role where tenant_id = '{Tenant.Value}';
                delete from platform.membership where tenant_id = '{Tenant.Value}';
                delete from platform.mfa_recovery_code where identity_id in (select id from platform.identity where tenant_id = '{Tenant.Value}');
                delete from platform.identity where tenant_id = '{Tenant.Value}';
                delete from platform.branch where tenant_id = '{Tenant.Value}';
                delete from platform.legal_entity where tenant_id = '{Tenant.Value}';
                delete from platform.tenant where id = '{Tenant.Value}';

                reset app.tenant_id;
            ";
            await ExecuteAdminSqlAsync(cleanupSql);
        }
    }

    private sealed record CsrfResponse(string Token);
}
