using Core.Identity;
using Core.Entitlements;
using Core.Messaging;
using Core.Services;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Shared.Primitives.Identifiers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class HrMembershipDeactivationIntegrationTests : DatabaseIntegrationTestBase
{
    [HrPostgresFact]
    public async Task EffectiveOffboardingRevokesLinkedMembershipThroughLiveWorkerAndIgnoresReplay()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for HR Worker acceptance.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for HR Worker acceptance.");
        var seedPassword = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD")
            ?? throw new InvalidOperationException("The isolated Development Seed password is required.");
        Guid tenantId;
        Guid entityId;
        Guid actorId;
        Guid actorMembershipId;
        Guid employeeId;
        Guid employmentId;
        Guid targetMembershipId;
        Guid targetIdentityId;
        long employmentVersion;
        Guid oldSecurityStamp;

        await using (var admin = new NpgsqlConnection(adminConnectionString))
        {
            await admin.OpenAsync();
            await using (var scope = new NpgsqlCommand("select t.id,e.id from platform.tenant t join platform.legal_entity e on e.tenant_id=t.id and e.status='Active' where t.slug='atlas-trading' order by e.id limit 1", admin))
            await using (var reader = await scope.ExecuteReaderAsync())
            {
                Assert.True(await reader.ReadAsync(), "The canonical Atlas seed must contain an active legal entity.");
                tenantId = reader.GetGuid(0);
                entityId = reader.GetGuid(1);
            }
            await using (var actor = new NpgsqlCommand("select i.id,m.id from platform.identity i join platform.membership m on m.tenant_id=i.tenant_id and m.identity_id=i.id where i.tenant_id=$1 and i.email='admin@atlas.com' and i.status='Active' and m.status='Active' order by m.id limit 1", admin))
            {
                actor.Parameters.AddWithValue(tenantId);
                await using var reader = await actor.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync(), "The seeded Atlas admin membership is required.");
                actorId = reader.GetGuid(0);
                actorMembershipId = reader.GetGuid(1);
            }
            await using (var target = new NpgsqlCommand("""
                select e.id, em.id, em.legal_entity_id, em.version, e.membership_id, m.identity_id, i.security_stamp
                from business_hr.employee e
                join business_hr.employment em on em.tenant_id=e.tenant_id and em.employee_id=e.id
                join platform.membership m on m.tenant_id=e.tenant_id and m.id=e.membership_id and m.status='Active'
                join platform.identity i on i.tenant_id=m.tenant_id and i.id=m.identity_id and i.status='Active'
                where e.tenant_id=$1 and em.legal_entity_id=$2 and e.membership_id is not null and em.status='Active'
                order by e.english_name, em.id limit 1
                """, admin))
            {
                target.Parameters.AddWithValue(tenantId);
                target.Parameters.AddWithValue(entityId);
                await using var reader = await target.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync(), "An active seeded HR employee linked to an active membership is required.");
                employeeId = reader.GetGuid(0);
                employmentId = reader.GetGuid(1);
                entityId = reader.GetGuid(2);
                employmentVersion = reader.GetInt64(3);
                targetMembershipId = reader.GetGuid(4);
                targetIdentityId = reader.GetGuid(5);
                oldSecurityStamp = reader.GetGuid(6);
            }
        }

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtimeConnectionString)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await LoginAsync(client, "admin@atlas.com", seedPassword, tenantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var change = new Modules.Hr.DTOs.ChangeEmploymentStatusRequest(Modules.Hr.Entities.EmploymentStatus.Terminated,
            today, "RESIGNATION", employmentVersion,
            new Modules.Hr.DTOs.OffboardingPlanRequest("Resignation", today, today, true, "LastWorkingDay"));
        using (var statusChange = new HttpRequestMessage(HttpMethod.Post,
                   $"/api/v1/hr/employees/{employeeId:D}/employments/{employmentId:D}/status?legalEntityId={entityId:D}")
               { Content = JsonContent.Create(change) })
        {
            statusChange.Headers.Add("X-CSRF-TOKEN", await GetCsrfTokenAsync(client));
            using var response = await client.SendAsync(statusChange);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        OutboxPublishedMessage sourceMessage;
        await using (var admin = new NpgsqlConnection(adminConnectionString))
        {
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand("select id,payload::text,occurred_at,correlation_id,causation_id,source_module,trace_parent,attempts from platform.outbox_message where tenant_id=$1 and message_type='HrMembershipDeactivationRequestedV1' and causation_id=$2 order by occurred_at desc limit 1", admin);
            command.Parameters.AddWithValue(tenantId);
            command.Parameters.AddWithValue(employmentId);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "HR must commit the membership deactivation event to its outbox.");
            sourceMessage = new(reader.GetGuid(0), "HrMembershipDeactivationRequestedV1", reader.GetString(1),
                new(tenantId), reader.GetFieldValue<DateTimeOffset>(2), reader.GetGuid(3), reader.GetGuid(4),
                reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetInt32(7));
        }

        Process? worker = null;
        try
        {
            worker = await StartWorkerAsync(runtimeConnectionString);
            Assert.True(await EventuallyAsync(async () =>
                Convert.ToBoolean(await ScalarAsync(adminConnectionString, """
                    select exists(select 1 from platform.inbox_message where tenant_id=$1
                        and consumer_endpoint='hr-membership-deactivation' and message_id=$2 and processed_at is not null)
                    and exists(select 1 from platform.membership where tenant_id=$1 and id=$3 and status='Revoked')
                    and exists(select 1 from platform.identity where tenant_id=$1 and id=$4 and security_stamp<>$5)
                    """, tenantId, sourceMessage.MessageId, targetMembershipId, targetIdentityId, oldSecurityStamp),
                    System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromMinutes(2)),
                "The live Worker must schedule and execute effective-date membership deactivation after HR outbox delivery.");

            Assert.True(await WaitForHrQueueDrainAsync(TimeSpan.FromSeconds(10)),
                "The HR consumer queue must be idle after processing the original outbox event.");
            await PublishDuplicateAsync(sourceMessage);
            Assert.True(await WaitForHrQueueDrainAsync(TimeSpan.FromSeconds(15)),
                "RabbitMQ must deliver and the live Worker must acknowledge the duplicate message before replay idempotency is asserted.");
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                select count(*) from platform.inbox_message where tenant_id=$1
                    and consumer_endpoint='hr-membership-deactivation' and message_id=$2 and processed_at is not null
                    and attempts=1
                """, tenantId, sourceMessage.MessageId), System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                select count(*) from platform.membership where tenant_id=$1 and id=$2 and status='Revoked'
                """, tenantId, targetMembershipId), System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(adminConnectionString, """
                select count(*) from platform.identity where tenant_id=$1 and id=$2 and security_stamp<>$3
                """, tenantId, targetIdentityId, oldSecurityStamp), System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            if (worker is not null) await StopWorkerAsync(worker);
        }
    }

    [HrPostgresFact]
    public async Task DeactivationRevokesOnlyRequestedMembershipAndInvalidatesExistingSessions()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("TODIR_P04_ADMIN_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_P04_ADMIN_CONNECTION for HR PostgreSQL integration tests.");
        var runtimeConnectionString = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for HR PostgreSQL integration tests.");
        var tenantId = Guid.Empty;
        var identityId = Guid.CreateVersion7();
        var otherIdentityId = Guid.CreateVersion7();
        var targetMembershipId = Guid.CreateVersion7();
        var otherMembershipId = Guid.CreateVersion7();
        var oldSecurityStamp = Guid.CreateVersion7();

        await using (var admin = new NpgsqlConnection(adminConnectionString))
        {
            await admin.OpenAsync();
            await using (var findTenant = new NpgsqlCommand("select id from platform.tenant where slug='atlas-trading'", admin))
                tenantId = (Guid)(await findTenant.ExecuteScalarAsync() ?? throw new InvalidOperationException("The HR integration database must contain the canonical Atlas development seed."));
            await using (var insertIdentity = new NpgsqlCommand("insert into platform.identity(id,normalized_email,email_verified,password_hash,status,created_at,security_stamp,version,tenant_id,email,name,login_prefix,must_change_password) values($1,$2,false,'not-used','Active',now(),$3,1,$4,$5,$6,$7,false),($8,$9,false,'not-used','Active',now(),$10,1,$4,$11,$12,$13,false)", admin))
            {
                insertIdentity.Parameters.AddWithValue(identityId); insertIdentity.Parameters.AddWithValue($"HR-LIFECYCLE-{identityId:N}@example.invalid");
                insertIdentity.Parameters.AddWithValue(oldSecurityStamp); insertIdentity.Parameters.AddWithValue(tenantId);
                insertIdentity.Parameters.AddWithValue($"hr-lifecycle-{identityId:N}@example.invalid"); insertIdentity.Parameters.AddWithValue("HR lifecycle target");
                insertIdentity.Parameters.AddWithValue($"hr-lifecycle-{identityId:N}"); insertIdentity.Parameters.AddWithValue(otherIdentityId);
                insertIdentity.Parameters.AddWithValue($"HR-LIFECYCLE-{otherIdentityId:N}@example.invalid"); insertIdentity.Parameters.AddWithValue(Guid.CreateVersion7());
                insertIdentity.Parameters.AddWithValue($"hr-lifecycle-{otherIdentityId:N}@example.invalid"); insertIdentity.Parameters.AddWithValue("HR lifecycle other");
                insertIdentity.Parameters.AddWithValue($"hr-lifecycle-{otherIdentityId:N}");
                await insertIdentity.ExecuteNonQueryAsync();
            }
            await using var insertMemberships = new NpgsqlCommand("insert into platform.membership(id,tenant_id,identity_id,display_name,status,created_at,version) values($1,$3,$2,'HR lifecycle target','Active',now(),1),($4,$3,$5,'HR lifecycle other','Active',now(),1)", admin);
            insertMemberships.Parameters.AddWithValue(targetMembershipId); insertMemberships.Parameters.AddWithValue(identityId); insertMemberships.Parameters.AddWithValue(tenantId);
            insertMemberships.Parameters.AddWithValue(otherMembershipId); insertMemberships.Parameters.AddWithValue(otherIdentityId);
            await insertMemberships.ExecuteNonQueryAsync();
        }

        await using var dataSource = NpgsqlDataSource.Create(runtimeConnectionString);
        var entitlementVerifier = new HmacEntitlementVerifier(new Dictionary<string, byte[]>
        {
            ["current"] = System.Text.Encoding.UTF8.GetBytes(DevelopmentEntitlementSigning.SigningKey)
        });
        var iam = new NpgsqlUserAccountAdminStore(dataSource, new NpgsqlAuditWriter(dataSource), TimeProvider.System, entitlementVerifier);
        Assert.True(await iam.DeactivateMembershipAsync(new(tenantId), targetMembershipId, "RESIGNATION"));
        Assert.False(await iam.DeactivateMembershipAsync(new(tenantId), targetMembershipId, "RESIGNATION"));

        await using var verify = new NpgsqlConnection(adminConnectionString);
        await verify.OpenAsync();
        await using var query = new NpgsqlCommand("select m1.status,m2.status,i.security_stamp from platform.membership m1 join platform.membership m2 on m2.tenant_id=m1.tenant_id join platform.identity i on i.tenant_id=m1.tenant_id and i.id=m1.identity_id where m1.tenant_id=$1 and m1.id=$2 and m2.id=$3", verify);
        query.Parameters.AddWithValue(tenantId); query.Parameters.AddWithValue(targetMembershipId); query.Parameters.AddWithValue(otherMembershipId);
        await using var reader = await query.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("Revoked", reader.GetString(0));
        Assert.Equal("Active", reader.GetString(1));
        Assert.NotEqual(oldSecurityStamp, reader.GetGuid(2));
    }

    private static async Task LoginAsync(HttpClient client, string email, string password, Guid tenantId)
    {
        var token = await GetCsrfTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email, password })
        };
        request.Headers.Add("X-CSRF-TOKEN", token);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(tenantId, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("tenantId").GetGuid());
    }

    private static async Task<string> GetCsrfTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()
            ?? throw new InvalidOperationException("The API did not issue a CSRF token.");
    }

    private static async Task<Process> StartWorkerAsync(string connectionString)
    {
        var repository = new DirectoryInfo(Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "backend", "DbMigrator", "DbMigrator.csproj")))
            repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("The repository root could not be located for HR Worker acceptance.");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet", "run --configuration Release --project backend/Worker/Worker.csproj --no-build --no-restore --no-launch-profile")
            {
                WorkingDirectory = repository.FullName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        worker.StartInfo.Environment["DOTNET_ENVIRONMENT"] = "Development";
        worker.StartInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        worker.StartInfo.Environment["TODIR_DATABASE_CONNECTION"] = connectionString;
        worker.StartInfo.Environment["TODIR_RABBITMQ_CONSUMER"] = "true";
        worker.StartInfo.Environment["TODIR_FILE_LOGGING_ENABLED"] = "false";
        foreach (var name in new[] { "TODIR_RABBITMQ_HOST", "TODIR_RABBITMQ_PORT", "TODIR_RABBITMQ_USER", "TODIR_RABBITMQ_PASSWORD", "TODIR_RABBITMQ_VHOST" })
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException($"Configured Development Worker setting {name} is required.");
            worker.StartInfo.Environment[name] = value;
        }
        worker.OutputDataReceived += (_, args) =>
        {
            if (args.Data is null) return;
            Console.WriteLine($"[hr-worker] {args.Data}");
            if (args.Data.Contains("Application started.", StringComparison.Ordinal)) started.TrySetResult();
        };
        worker.ErrorDataReceived += (_, args) => { if (args.Data is not null) Console.Error.WriteLine($"[hr-worker] {args.Data}"); };
        worker.Start();
        worker.BeginOutputReadLine();
        worker.BeginErrorReadLine();
        try { await started.Task.WaitAsync(TimeSpan.FromSeconds(45)); }
        catch
        {
            await StopWorkerAsync(worker);
            throw;
        }
        return worker;
    }

    private static async Task StopWorkerAsync(Process worker)
    {
        if (!worker.HasExited)
        {
            try { worker.Kill(true); } catch { }
            await worker.WaitForExitAsync();
        }
        worker.Dispose();
    }

    private static async Task PublishDuplicateAsync(OutboxPublishedMessage message)
    {
        var hostName = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "localhost";
        var port = int.TryParse(Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PORT"), out var configuredPort) ? configuredPort : 5672;
        var userName = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        var password = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD") ?? throw new InvalidOperationException("RabbitMQ credentials are required.");
        var vhost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        var hostUri = new UriBuilder("rabbitmq", hostName)
        {
            Port = port,
            Path = $"/{Uri.EscapeDataString(vhost.StartsWith('/') ? vhost : "/" + vhost)}"
        }.Uri;
        var bus = Bus.Factory.CreateUsingRabbitMq(config => config.Host(hostUri, host =>
        {
            host.Username(userName);
            host.Password(password);
        }));
        await bus.StartAsync();
        try { await bus.Publish(message); }
        finally { await bus.StopAsync(); }
    }

    private static async Task<bool> WaitForHrQueueDrainAsync(TimeSpan timeout)
    {
        var host = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_HOST") ?? "localhost";
        var user = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_USER") ?? "todir";
        var password = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_PASSWORD")
            ?? throw new InvalidOperationException("RabbitMQ credentials are required.");
        var vhost = Environment.GetEnvironmentVariable("TODIR_RABBITMQ_VHOST") ?? "/erp-dev";
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var credential = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{user}:{password}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credential);
        var uri = new UriBuilder("http", host)
        {
            Port = 15672,
            Path = $"/api/queues/{Uri.EscapeDataString(vhost)}/hr-membership-deactivation"
        }.Uri;
        return await EventuallyAsync(async () =>
        {
            using var response = await client.GetAsync(uri);
            if (response.StatusCode == HttpStatusCode.NotFound) return false;
            response.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return body.RootElement.GetProperty("messages_ready").GetInt32() == 0
                && body.RootElement.GetProperty("messages_unacknowledged").GetInt32() == 0;
        }, timeout);
    }

    private static async Task<object?> ScalarAsync(string connectionString, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.AddWithValue(value);
        return await command.ExecuteScalarAsync();
    }

    private static async Task<bool> EventuallyAsync(Func<Task<bool>> predicate, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        do
        {
            if (await predicate()) return true;
            await Task.Delay(100);
        } while (DateTimeOffset.UtcNow < deadline);
        return false;
    }

    private sealed class HrPostgresFactAttribute : FactAttribute
    {
        public HrPostgresFactAttribute()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("TODIR_HR_TEST_DATABASE"), "1", StringComparison.Ordinal))
                Skip = "Set TODIR_HR_TEST_DATABASE=1 only for a disposable PostgreSQL database with the canonical development seed.";
        }
    }
}
