using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Core.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Shared.Primitives.Identifiers;
using Xunit;
using Xunit.Abstractions;

namespace KernelIntegrationTests;

[Collection("database-integration")]
public sealed class Rel1ComplianceBrowserAcceptanceRunnerTests(ITestOutputHelper output)
{
    private static readonly Guid Tenant = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf101");
    private static readonly Guid OperatorIdentity = Guid.Parse("26cdd4dd-5bda-4fbd-8544-7cb3c0abf104");

    [Fact]
    public async Task ResetsOnlyAcceptanceOperatorThenRunsAuthenticatedRealBrowserAcceptance()
    {
        var runtime = Environment.GetEnvironmentVariable("TODIR_DATABASE_CONNECTION")
            ?? throw new InvalidOperationException("Set TODIR_DATABASE_CONNECTION for REL1 browser acceptance.");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("TODIR_DATABASE_CONNECTION", runtime)
            .UseSetting("TODIR_ENTITLEMENT_HMAC_KEY", Core.Entitlements.DevelopmentEntitlementSigning.SigningKey)
            .UseSetting("TODIR_RABBITMQ_HOST", string.Empty));

        var password = await factory.Services.GetRequiredService<IUserAccountAdminStore>()
            .ResetPasswordAsync(new TenantId(Tenant), new IdentityId(OperatorIdentity), CancellationToken.None);
        Assert.False(string.IsNullOrWhiteSpace(password));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(System.Net.HttpStatusCode.OK, csrfResponse.StatusCode);
        using var csrfJson = await csrfResponse.Content.ReadFromJsonAsync<JsonDocument>();
        var csrf = csrfJson!.RootElement.GetProperty("token").GetString()!;
        using var loginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = "operator@rel1-acceptance.local", password })
        };
        loginRequest.Headers.Add("X-CSRF-TOKEN", csrf);
        using var loginResponse = await client.SendAsync(loginRequest);
        Assert.Equal(System.Net.HttpStatusCode.OK, loginResponse.StatusCode);
        using var loginJson = await loginResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("ChangePassword", loginJson!.RootElement.GetProperty("state").GetString());
        var challenge = loginJson.RootElement.GetProperty("challengeToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(challenge));

        var browserPassword = "Rel1R107-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "a7";
        using var changeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/password/initial")
        {
            Content = JsonContent.Create(new { challengeToken = challenge, newPassword = browserPassword })
        };
        changeRequest.Headers.Add("X-CSRF-TOKEN", csrf);
        using var changeResponse = await client.SendAsync(changeRequest);
        Assert.Equal(System.Net.HttpStatusCode.OK, changeResponse.StatusCode);
        using var changeJson = await changeResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Authenticated", changeJson!.RootElement.GetProperty("state").GetString());
        Assert.Equal(Tenant, changeJson.RootElement.GetProperty("tenantId").GetGuid());

        var frontend = FindFrontendDirectory();
        var start = new ProcessStartInfo("cmd.exe")
        {
            WorkingDirectory = frontend,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("/d");
        start.ArgumentList.Add("/s");
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("pnpm exec playwright test tests/e2e/compliance-invoice-status-real-stack.spec.ts --project=chromium --workers=1");
        start.Environment["PLAYWRIGHT_BASE_URL"] = "http://127.0.0.1:5174";
        start.Environment["TODIR_REL1_ACCEPTANCE_PASSWORD"] = browserPassword;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Playwright could not be started for the authenticated REL1 browser acceptance.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var standardOutput = await stdout;
            var standardError = await stderr;
            output.WriteLine(standardOutput);
            if (!string.IsNullOrWhiteSpace(standardError)) output.WriteLine(standardError);
            Assert.Equal(0, process.ExitCode);
        }
        catch
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        finally
        {
            Environment.SetEnvironmentVariable("TODIR_REL1_ACCEPTANCE_PASSWORD", null);
        }
    }

    private static string FindFrontendDirectory()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "frontend", "package.json");
            if (File.Exists(candidate)) return Path.GetDirectoryName(candidate)!;
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("Repository frontend directory was not found from the integration test output path.");
    }
}
