using Npgsql;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using Shared.Primitives.Identifiers;
using Core.Entitlements;
using Core.Identity;
using Core.Modules;
using Core.Services;
using Core.Transactions;
using Core.Messaging;
using System.Text;
using System.Text.Json;
using Core.Security;
using Core.Authorization;
using Core.ControlPlane;
using Core.Ai;
using Shared.Contracts.Platform;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Security.Cryptography;
using MassTransit;
using Core.Caching;
using Core.Communication;
using Core.IndustryProfiles;
using Shared.Contracts.Communication;
using Shared.Contracts.Ai;
using Shared.Contracts.Accounting;
using Shared.Contracts.Banking;
using Shared.Contracts.Catalog;
using Shared.Contracts.Directory;
using Shared.Contracts.FinanceBase;
using Shared.Contracts.Inventory;
using Shared.Contracts.Support;

namespace Core.Hosting;

public static class PlatformHostingExtensions
{
    private static readonly string[] MissingAdministratorCredential = ["administrator_credential_setup"];
    private static readonly string[] CustomerSupportReadPermissions = ["support.case.read"];

    private static readonly string[] NotificationInboxPermissions =
        ["purchasing.request.read", "support.case.read", "expenses.read", "projects.read"];

    public static IServiceCollection AddCore(this IServiceCollection services, IConfiguration configuration, Action<IBusRegistrationConfigurator>? configureConsumers = null)
    {
        var connectionString = configuration.GetRuntimeConnectionString();
        NpgsqlDataSource? platformDataSource = null;
        services.AddHttpContextAccessor();
        services.AddHttpClient("communication-meta", client =>
        {
            client.BaseAddress = new Uri(configuration["TODIR_META_WHATSAPP_BASE_URL"] ?? "https://graph.facebook.com");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddHttpClient("communication-twilio", client =>
        {
            client.BaseAddress = new Uri(configuration["TODIR_TWILIO_BASE_URL"] ?? "https://api.twilio.com");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddHttpClient("communication-email-relay", client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddRabbitMq(configuration, configureConsumers);
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            if (int.TryParse(configuration["TODIR_DB_MAX_POOL_SIZE"], out var maxPoolSize) && maxPoolSize > 0)
            {
                var boundedConnection = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = maxPoolSize };
                connectionString = boundedConnection.ConnectionString;
            }
            var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
            dataSourceBuilder.ConnectionStringBuilder.CommandTimeout = int.TryParse(configuration["TODIR_DB_COMMAND_TIMEOUT_SECONDS"], out var commandTimeout) && commandTimeout > 0 ? commandTimeout : 15;
            platformDataSource = dataSourceBuilder.Build();
            services.AddSingleton(platformDataSource);
            services.AddDbContext<OpenIddictStoreContext>(options => options.UseNpgsql(connectionString));
            services.AddOpenIddict()
                .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<OpenIddictStoreContext>())
                .AddServer(options =>
                {
                    options.SetAuthorizationEndpointUris("/connect/authorize")
                        .SetTokenEndpointUris("/connect/token")
                        .SetRevocationEndpointUris("/connect/revoke")
                        .SetIntrospectionEndpointUris("/connect/introspect")
                        .AllowAuthorizationCodeFlow()
                        .AllowRefreshTokenFlow()
                        .RequireProofKeyForCodeExchange()
                        .SetAccessTokenLifetime(TimeSpan.FromMinutes(5))
                        .SetRefreshTokenLifetime(TimeSpan.FromDays(30))
                        .SetRefreshTokenReuseLeeway(TimeSpan.Zero);
                    options.Configure(serverOptions =>
                    {
                        serverOptions.CodeChallengeMethods.Clear();
                        serverOptions.CodeChallengeMethods.Add("S256");
                    });
                    if (string.Equals(configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase))
                    {
                        options.AddDevelopmentEncryptionCertificate().AddDevelopmentSigningCertificate();
                    }
                    else
                    {
                        options.AddEncryptionCertificate(LoadOAuthCertificate(configuration, "TODIR_OAUTH_ENCRYPTION_CERTIFICATE_BASE64", "TODIR_OAUTH_ENCRYPTION_CERTIFICATE_PASSWORD"));
                        options.AddSigningCertificate(LoadOAuthCertificate(configuration, "TODIR_OAUTH_SIGNING_CERTIFICATE_BASE64", "TODIR_OAUTH_SIGNING_CERTIFICATE_PASSWORD"));
                    }
                    options.UseAspNetCore()
                        .EnableAuthorizationEndpointPassthrough();
                    if (string.Equals(configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase))
                        options.UseAspNetCore().DisableTransportSecurityRequirement();
                })
                .AddValidation(options =>
                {
                    options.UseLocalServer();
                    options.UseAspNetCore();
                });
        }
        services.AddPlatformCaching(configuration, platformDataSource, configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"]);
        services.AddSingleton<IIdentityStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlIdentityStore(dataSource) : new NullIdentityStore());
        services.AddSingleton<IUserNavigationPreferencesStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlUserNavigationPreferencesStore(dataSource)
            : new NullUserNavigationPreferencesStore());
        services.AddSingleton<IUserDisplayPreferencesStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlUserDisplayPreferencesStore(dataSource)
            : new NullUserDisplayPreferencesStore());
        services.AddSingleton<IUserAccountAdminStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlUserAccountAdminStore(dataSource, provider.GetRequiredService<IAuditWriter>(), provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IEntitlementVerifier>())
            : new NullUserAccountAdminStore());
        services.AddSingleton<IPlatformMembershipLifecycleCapability>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlUserAccountAdminStore(dataSource, provider.GetRequiredService<IAuditWriter>(), provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IEntitlementVerifier>())
            : new NullUserAccountAdminStore());
        services.AddSingleton<IPlatformAdminSurfaceStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlPlatformAdminSurfaceStore(dataSource) : new NullPlatformAdminSurfaceStore());
        services.AddSingleton<ILegalEntityFinancialReadStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlLegalEntityFinancialReadStore(dataSource) : new NullLegalEntityFinancialReadStore());
        services.AddSingleton<IPlatformOrganizationCapabilities>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlPlatformOrganizationCapabilities(dataSource)
            : new NullPlatformOrganizationCapabilities());
        services.AddSingleton(new S3FileDownloadUrlProvider(configuration));
        services.AddSingleton<S3PlatformFileStorage>();
        services.AddSingleton<IPlatformFileMalwareScanner, ClamAvFileScanner>();
        services.AddSingleton<Shared.Contracts.Platform.IPlatformFileReferenceCapability>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlPlatformFileReferenceCapability(dataSource, provider.GetRequiredService<S3FileDownloadUrlProvider>(), provider.GetRequiredService<TimeProvider>())
            : new NullPlatformFileReferenceCapability());
        services.AddSingleton<IPlatformFileUploadCapability>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlPlatformFileUploadCapability(dataSource, provider.GetRequiredService<S3PlatformFileStorage>(), provider.GetRequiredService<IPlatformFileMalwareScanner>(), provider.GetRequiredService<TimeProvider>())
            : new NullPlatformFileUploadCapability());
        services.AddSingleton<IPlatformGeneratedTenantExportFileStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlGeneratedTenantExportFileStore(dataSource, provider.GetRequiredService<S3PlatformFileStorage>(), provider.GetRequiredService<TimeProvider>())
            : throw new InvalidOperationException("platform.tenant_export_requires_database"));
        services.AddSingleton<ITenantDataExportOrchestrator>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlTenantDataExportOrchestrator(dataSource, provider.GetRequiredService<IPlatformGeneratedTenantExportFileStore>(),
                provider.GetServices<ITenantExportDatasetContribution>(), provider.GetServices<IModuleManifestProvider>(), provider.GetRequiredService<TimeProvider>())
            : throw new InvalidOperationException("platform.tenant_export_requires_database"));
        services.AddSingleton<ITenantExportDatasetContribution>(provider => new PlatformTenantExportContribution(provider.GetRequiredService<NpgsqlDataSource>()));
        services.AddSingleton<NpgsqlPlatformApprovalCapability>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlPlatformApprovalCapability(dataSource, provider.GetRequiredService<TimeProvider>())
            : throw new InvalidOperationException("platform.approvals_requires_database"));
        services.AddSingleton<IPlatformApprovalCapability>(provider => provider.GetRequiredService<NpgsqlPlatformApprovalCapability>());
        services.AddSingleton<ITransactionalPlatformApprovalCapability>(provider => provider.GetRequiredService<NpgsqlPlatformApprovalCapability>());
        services.AddSingleton<NpgsqlPlatformApprovalResponsibilityCapability>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlPlatformApprovalResponsibilityCapability(dataSource, provider.GetRequiredService<TimeProvider>())
            : throw new InvalidOperationException("platform.approval_responsibility_requires_database"));
        services.AddSingleton<IPlatformApprovalResponsibilityCapability>(provider => provider.GetRequiredService<NpgsqlPlatformApprovalResponsibilityCapability>());
        services.AddSingleton<IPlatformApprovalWorkEligibilityCapability>(provider => provider.GetRequiredService<NpgsqlPlatformApprovalResponsibilityCapability>());
        var cookieSecurePolicy = Enum.TryParse<CookieSecurePolicy>(configuration["TODIR_COOKIE_SECURE_POLICY"], ignoreCase: true, out var configuredCookieSecurePolicy)
            ? configuredCookieSecurePolicy
            : CookieSecurePolicy.Always;
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "todir_session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = cookieSecurePolicy;
            options.Cookie.SameSite = SameSiteMode.Strict;
            // The server-side registry, not the cookie middleware, owns inactivity
            // and reauthentication deadlines. Sliding the cookie would otherwise
            // make a stale browser credential appear alive across instances.
            options.SlidingExpiration = false;
            options.ExpireTimeSpan = TimeSpan.FromHours(24);
            options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
            options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
            options.Events.OnValidatePrincipal = async context =>
            {
                var identityClaim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var tenantClaim = context.Principal?.FindFirstValue("tenant_id");
                var stampClaim = context.Principal?.FindFirstValue("security_stamp");
                var sessionClaim = context.Principal?.FindFirstValue("session_id");
                Guid identityId = default, tenantId = default, securityStamp = default, sessionId = default;
                var valid = Guid.TryParse(identityClaim, out identityId)
                    && Guid.TryParse(tenantClaim, out tenantId)
                    && Guid.TryParse(stampClaim, out securityStamp)
                    && Guid.TryParse(sessionClaim, out sessionId);
                if (valid)
                {
                    try
                    {
                        valid = await context.HttpContext.RequestServices.GetRequiredService<ISessionService>().ValidateAsync(sessionId, new(identityId), new(tenantId), securityStamp, context.HttpContext.RequestAborted);
                    }
                    catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested) { throw; }
                    catch (Exception) { valid = false; }
                }
                if (!valid)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
            };
        });
        services.AddSingleton<IControlPlaneTenantAccessPolicy>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneTenantAccessPolicy(dataSource)
            : new NoControlPlaneTenantAccessPolicy());
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, SessionAuthorityHandler>();
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new SessionAuthorityRequirement())
                .Build();
        });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(SessionPolicy.FromConfiguration(configuration));
        services.AddSingleton<ISessionService>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlSessionService(dataSource, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<SessionPolicy>())
            : new SessionService(provider.GetRequiredService<TimeProvider>(), policy: provider.GetRequiredService<SessionPolicy>()));
        services.AddSingleton<IMobileSessionService>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlMobileSessionService(dataSource, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<SessionPolicy>())
            : new MobileSessionService(provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<SessionPolicy>()));
        services.AddSingleton<IMfaService, MfaService>();
        services.AddDataProtection();
        services.AddSingleton<IPlatformProtectedValueResolver, PlatformProtectedValueResolver>();
        services.AddSingleton<IMfaCredentialStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlMfaCredentialStore(dataSource) : new InMemoryMfaCredentialStore());
        services.AddSingleton<IMfaEnrollmentStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlMfaEnrollmentStore(dataSource) : new InMemoryMfaEnrollmentStore(provider.GetRequiredService<IMfaCredentialStore>()));
        services.AddSingleton<MfaCredentialManager>();
        services.AddSingleton<IAuthenticationChallengeStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlAuthenticationChallengeStore(dataSource) : new InMemoryAuthenticationChallengeStore(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<AuthenticationFlowService>();
        services.AddSingleton<FileUploadPolicy>();
        services.AddSingleton<SupportAccessService>();
        services.AddSingleton<ISupportAccessWorkflow>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlSupportAccessWorkflow(dataSource, provider.GetRequiredService<IAuditWriter>(), provider.GetRequiredService<TimeProvider>())
            : new InMemorySupportAccessWorkflow(provider.GetRequiredService<SupportAccessService>()));
        services.AddSingleton<IImportCheckpointStore, InMemoryImportCheckpointStore>();
        var entitlementKey = configuration["TODIR_ENTITLEMENT_HMAC_KEY"]?.Trim();
        var isDevelopment = string.Equals(configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(entitlementKey) && isDevelopment) entitlementKey = DevelopmentEntitlementSigning.SigningKey;
        if (!isDevelopment && (entitlementKey is null || entitlementKey.Length != 64 || entitlementKey.Any(character => !Uri.IsHexDigit(character))))
            throw new InvalidOperationException("platform.entitlement_hmac_key_invalid");
        var entitlementKeyBytes = string.IsNullOrWhiteSpace(entitlementKey)
            ? null
            : isDevelopment ? Encoding.UTF8.GetBytes(entitlementKey) : Convert.FromHexString(entitlementKey);
        services.AddSingleton<IEntitlementVerifier>(_ => new HmacEntitlementVerifier(entitlementKeyBytes is null ? new Dictionary<string, byte[]>() : new Dictionary<string, byte[]> { ["current"] = entitlementKeyBytes }));
        services.AddSingleton<IEntitlementGuard, EntitlementGuard>();
        services.AddSingleton<IEntitlementSnapshotStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlEntitlementSnapshotStore(dataSource)
            : new NullEntitlementSnapshotStore());
        services.AddSingleton<ICapabilityResolver, CapabilityResolver>();
        services.AddSingleton<IPermissionAuthorizer, PermissionAuthorizer>();
        services.AddSingleton(new AuthorizationSubjectCacheOptions(configuration.GetValue("TODIR_AUTHORIZATION_REQUEST_CACHE_ENABLED", true)));
        services.AddSingleton<IAuthorizationSubjectStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlAuthorizationSubjectStore(dataSource, provider.GetRequiredService<IHttpContextAccessor>(), provider.GetRequiredService<AuthorizationSubjectCacheOptions>())
            : new NullAuthorizationSubjectStore());
        services.AddSingleton<IControlPlaneOperatorAuthority>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneOperatorAuthority(dataSource)
            : new UnavailableControlPlaneOperatorAuthority());
        services.AddSingleton<IControlPlaneOperatorDirectory>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneOperatorDirectory(dataSource)
            : new UnavailableControlPlaneOperatorDirectory());
        services.AddSingleton<IControlPlaneProvisioning>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new ControlPlaneProvisioningService(dataSource, provider.GetRequiredService<IUserAccountAdminStore>(), provider.GetServices<IModuleManifestProvider>(), provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneProvisioning());
        services.AddSingleton<IControlPlaneInquiryService>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneInquiryService(dataSource, provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneInquiryService());
        services.AddSingleton<IControlPlaneCustomerService>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneCustomerService(dataSource, provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneCustomerService());
        services.AddSingleton<IControlPlaneOperatorAlerts>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneOperatorAlerts(dataSource)
            : new UnavailableControlPlaneOperatorAlerts());
        services.AddSingleton<IControlPlaneCommercialService>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneCommercialService(dataSource, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IConfiguration>(), provider.GetService<IModuleRegistry>(), provider.GetRequiredService<IHostEnvironment>())
            : new UnavailableControlPlaneCommercialService());
        services.AddSingleton<IControlPlaneCollections>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneCollections(dataSource, provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneCollections());
        services.AddSingleton<IControlPlaneReminderPolicy>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneReminderPolicy(dataSource, provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneReminderPolicy());
        services.AddSingleton<IControlPlaneAccessRestrictionService>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneAccessRestrictionService(dataSource, provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneAccessRestrictionService());
        services.AddSingleton<IControlPlaneDashboard>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneDashboard(dataSource, provider.GetRequiredService<TimeProvider>())
            : new UnavailableControlPlaneDashboard());
        services.AddSingleton<IControlPlaneOperations>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlControlPlaneOperations(dataSource)
            : new UnavailableControlPlaneOperations());
        services.AddSingleton<IModuleLifecycleEnforcer>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlModuleLifecycleEnforcer(dataSource, provider.GetService<IModuleRegistry>(), provider.GetService<IEntitlementSnapshotStore>(), provider.GetRequiredService<IEntitlementVerifier>())
            : new UnavailableModuleLifecycleEnforcer());
        var fileSigningSecret = configuration["TODIR_FILE_SIGNING_SECRET"];
        if (!string.IsNullOrWhiteSpace(fileSigningSecret)) services.AddSingleton<IFileAccessSigner>(_ => new HmacFileAccessSigner(fileSigningSecret));
        services.AddSingleton<IAuditWriter>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlAuditWriter(dataSource) : new InMemoryAuditWriter());
        services.AddSingleton<IRolePermissionAdministration>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new NpgsqlRolePermissionAdministration(dataSource, provider.GetRequiredService<TimeProvider>())
            : throw new InvalidOperationException("platform.role_admin_database_required"));
        services.AddSingleton<ISequenceAllocator>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlSequenceAllocator(dataSource) : new InMemorySequenceAllocator());
        services.AddSingleton<ITransactionalSequenceAllocator>(provider => (ITransactionalSequenceAllocator)provider.GetRequiredService<ISequenceAllocator>());
        services.AddSingleton<IMessageRetryPolicy, ExponentialMessageRetryPolicy>();
        services.AddSingleton<IMessageErrorStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlMessageErrorStore(dataSource) : new InMemoryMessageErrorStore());
        services.AddScoped<IMessageReplayService>(provider =>
        {
            var dataSource = provider.GetService<NpgsqlDataSource>();
            var publisher = provider.GetService<IPublishEndpoint>();
            return dataSource is not null && publisher is not null
                ? new NpgsqlMessageReplayService(dataSource, publisher, provider.GetRequiredService<IAuditWriter>())
                : new UnavailableMessageReplayService();
        });
        if (!string.IsNullOrWhiteSpace(connectionString)) services.AddSingleton<IInboxStore, NpgsqlInboxStore>();
        services.AddSingleton<ISettingsResolver, SettingsResolver>();
        services.AddSingleton<ICustomFieldRegistry, CustomFieldRegistry>();
        services.AddSingleton<IImportJobScheduler>(provider => provider.GetService<NpgsqlDataSource>() is not null
            ? new NpgsqlImportJobScheduler(provider.GetRequiredService<ITransactionCoordinator>())
            : new InMemoryImportJobScheduler());
        services.AddSingleton<INotificationStore>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource ? new NpgsqlNotificationStore(dataSource) : new InMemoryNotificationStore());
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<NpgsqlPlatformNotificationInboxCapability>();
            services.AddSingleton<IPlatformNotificationInboxCapability>(provider => provider.GetRequiredService<NpgsqlPlatformNotificationInboxCapability>());
            services.AddSingleton<IPlatformNotificationOccurrenceWriter>(provider => provider.GetRequiredService<NpgsqlPlatformNotificationInboxCapability>());
            services.AddSingleton<IPlatformNotificationDeviceRegistry>(provider => new NpgsqlPlatformNotificationDeviceRegistry(
                provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<IDataProtectionProvider>()));
            services.AddSingleton<IPlatformNotificationPreferenceStore>(provider => new NpgsqlPlatformNotificationPreferenceStore(provider.GetRequiredService<NpgsqlDataSource>()));
        }
        else
        {
            services.AddSingleton<IPlatformNotificationDeviceRegistry, UnavailablePlatformNotificationDeviceRegistry>();
            services.AddSingleton<IPlatformNotificationPreferenceStore, UnavailablePlatformNotificationPreferenceStore>();
        }
        services.AddSingleton<NotificationDispatcher>();
        services.AddSingleton<ICommunicationProviderAdapter, MetaWhatsAppAdapter>();
        services.AddSingleton<ICommunicationProviderAdapter, TwilioWhatsAppAdapter>();
        services.AddSingleton<ICommunicationProviderAdapter, EmailCommunicationAdapter>();
        services.AddSingleton<ICommunicationCredentialResolver, ConfigurationCommunicationCredentialResolver>();
        services.AddSingleton<ICommunicationWebhookSecretResolver, ConfigurationCommunicationWebhookSecretResolver>();
        services.AddSingleton<ICommunicationGateway>(provider => provider.GetService<NpgsqlDataSource>() is { } dataSource
            ? new CommunicationGateway(dataSource, provider.GetServices<ICommunicationProviderAdapter>())
            : new UnavailableCommunicationGateway());
        services.AddSingleton<IAiToolAuditSink, InMemoryAiToolAuditSink>();
        services.AddSingleton<IAiToolLayer, DeterministicAiToolLayer>();
        if (!string.IsNullOrWhiteSpace(connectionString)) services.AddSingleton<CommunicationInboundService>();
        if (!string.IsNullOrWhiteSpace(connectionString)) services.AddSingleton<ITransactionCoordinator, NpgsqlTransactionCoordinator>();
        services.AddSingleton<IModuleManifestProvider>(new StaticModuleManifestProvider(new ModuleManifest("platform-kernel", "1.0.0", 1, "L0", "kernel", false, "tenant", new([], []), new("platform", ["tenant-context", "authorization", "transaction-coordination", "approval-workflow", "approval-responsibility-policy", "approval-responsibility-member", "approval-responsibility-history", "notification-occurrence", "notification-occurrence-recipient"]), ["platform.role.manage", "platform.module.view", "platform.module.activate", "platform.module.deactivate", "platform.settings.manage", "platform.settings.read", "platform.audit.view", "platform.support_access.request", "platform.support_access.approve", "platform.message.replay", "platform.organization.read", "platform.identity.read", "platform.identity.manage", "platform.tenancy.read", "platform.tenancy.manage"], new(["tenant-context", "authorization", "transaction-coordination", "approval-workflow"], []), new([], []), new(false, "never_disable"))));
        services.AddSingleton<IModuleRegistry>(provider => new ModuleRegistry(provider.GetRequiredService<IEnumerable<IModuleManifestProvider>>().Select(source => source.Manifest)));
        services.AddSingleton<NpgsqlIndustryProfileQueries>(provider => new NpgsqlIndustryProfileQueries(
            provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<IModuleRegistry>(),
            provider.GetRequiredService<IEntitlementSnapshotStore>(), provider.GetRequiredService<IEntitlementVerifier>()));
        if (platformDataSource is not null) services.AddSingleton<NpgsqlIndustryProfileApplication>();
        services.AddSingleton<ModuleLifecycleService>();
        if (platformDataSource is not null) services.AddSingleton<NpgsqlModuleLifecycleCommandService>();
        return services;
    }

    public static WebApplication MapCore(this WebApplication app)
    {
        app.MapMethods("/connect/authorize", [HttpMethods.Get, HttpMethods.Post], async (HttpContext context, ISessionService sessions, IMobileSessionService mobileSessions, IConfiguration configuration, CancellationToken cancellationToken) =>
        {
            var request = Microsoft.AspNetCore.OpenIddictServerAspNetCoreHelpers.GetOpenIddictServerRequest(context);
            if (request is null) return Results.BadRequest(new { error = "invalid_request" });
            if (context.User.Identity?.IsAuthenticated != true)
            {
                var loginUri = configuration["TODIR_WEB_LOGIN_URI"];
                if (TryGetSafeWebLoginUri(loginUri, context, out var safeLoginUri))
                {
                    var currentRequest = $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}{context.Request.Path}{context.Request.QueryString}";
                    return Results.Redirect(QueryHelpers.AddQueryString(safeLoginUri, "oauth_return", currentRequest));
                }
                return Results.Unauthorized();
            }
            if (!TryGetSessionScope(context, out var sessionId, out var tenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            var session = await sessions.LoadAsync(sessionId, new(identityId), tenantId, cancellationToken);
            if (session is null) return Results.Unauthorized();
            var mobileSession = await mobileSessions.CreateAsync(new Core.Identity.Identity(new(identityId), string.Empty, true, IdentityStatus.Active, session.IssuedAt, null, session.SecurityStamp, TenantId: tenantId), new Core.Identity.Membership(session.MembershipId, tenantId, new(identityId), string.Empty, MembershipStatus.Active, session.LegalEntityId, session.BranchId, null, null, session.IssuedAt, 0), session.MfaVerifiedAt, cancellationToken);
            if (mobileSession is null) return Results.Unauthorized();
            var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
            identity.AddClaim(new Claim(OpenIddictConstants.Claims.Subject, identityId.ToString("D")));
            identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, identityId.ToString("D")));
            identity.AddClaim(new Claim("tenant_id", tenantId.Value.ToString("D")));
            identity.AddClaim(new Claim("membership_id", session.MembershipId.Value.ToString("D")));
            identity.AddClaim(new Claim("mobile_session_id", mobileSession.SessionId.ToString("D")));
            identity.AddClaim(new Claim("security_stamp", mobileSession.SecurityStamp.ToString("D")));
            var principal = new ClaimsPrincipal(identity);
            principal.SetScopes(request.GetScopes());
            principal.SetResources("todir-api");
            principal.SetDestinations(static claim => claim.Type switch
            {
                OpenIddictConstants.Claims.Subject => [OpenIddictConstants.Destinations.AccessToken, OpenIddictConstants.Destinations.IdentityToken],
                ClaimTypes.NameIdentifier => [OpenIddictConstants.Destinations.AccessToken],
                "tenant_id" or "membership_id" or "mobile_session_id" or "security_stamp" => [OpenIddictConstants.Destinations.AccessToken],
                _ => [OpenIddictConstants.Destinations.AccessToken]
            });
            return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }).RequireRateLimiting("auth");
        var group = app.MapGroup("/api/v1").RequireRateLimiting("api");
        var adminGroup = group.MapGroup("/admin");
        var publicGroup = group.MapGroup("/public");
        group.MapGet("/notifications", async (Guid? legalEntityId, DateTimeOffset? before, Guid? beforeId, int? pageSize, bool? unreadOnly,
            HttpContext context, IPlatformNotificationInboxCapability inbox, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (legalEntityId is not { } entityId) return Results.BadRequest(new { code = "platform.notification_legal_entity_required" });
            if (!await HasAnyLegalEntityPermissionAsync(context, entityId, NotificationInboxPermissions, subjects, authorizer, cancellationToken)) return Results.Forbid();
            try
            {
                return Results.Ok(await inbox.GetAsync(new(tenantId), actorId, membershipId, entityId,
                    before, beforeId, pageSize ?? 25, unreadOnly ?? false, cancellationToken));
            }
            catch (InvalidOperationException exception)
            {
                var status = exception.Message.EndsWith("denied", StringComparison.Ordinal) ? StatusCodes.Status403Forbidden : StatusCodes.Status400BadRequest;
                return Results.Problem(statusCode: status, title: "Notifications could not be loaded",
                    extensions: new Dictionary<string, object?> { ["code"] = exception.Message });
            }
        }).RequireAuthorization();
        group.MapGet("/notifications/delivery-statuses", async (Guid legalEntityId, Guid[]? notificationIds, HttpContext context,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, ICommunicationGateway communication,
            CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            if (!await HasAnyLegalEntityPermissionAsync(context, legalEntityId, NotificationInboxPermissions, subjects, authorizer, cancellationToken)) return Results.Forbid();
            if (notificationIds is null || notificationIds.Length > 25) return Results.BadRequest(new { code = "platform.notification_delivery_ids_invalid" });
            return Results.Ok(await communication.ListNotificationDeliveryStatusesAsync(new(tenantId), membershipId, legalEntityId, notificationIds, cancellationToken));
        }).RequireAuthorization();
        group.MapPost("/notifications/{notificationId:guid}/read", async (Guid notificationId, Guid? legalEntityId, HttpContext context,
            Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery, IPlatformNotificationInboxCapability inbox,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest(new { code = "security.csrf_invalid" });
            if (legalEntityId is not { } entityId) return Results.BadRequest(new { code = "platform.notification_legal_entity_required" });
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await HasAnyLegalEntityPermissionAsync(context, entityId, NotificationInboxPermissions, subjects, authorizer, cancellationToken)) return Results.Forbid();
            try
            {
                await inbox.MarkReadAsync(new(tenantId), actorId, membershipId, entityId, notificationId, cancellationToken);
                return Results.NoContent();
            }
            catch (InvalidOperationException exception)
            {
                var status = exception.Message.EndsWith("denied", StringComparison.Ordinal) ? StatusCodes.Status403Forbidden
                    : exception.Message.EndsWith("not_found", StringComparison.Ordinal) ? StatusCodes.Status404NotFound
                    : StatusCodes.Status400BadRequest;
                return Results.Problem(statusCode: status, title: "Notification could not be updated",
                    extensions: new Dictionary<string, object?> { ["code"] = exception.Message });
            }
        }).RequireAuthorization();
        group.MapPost("/notifications/read", async (MarkNotificationsReadRequest request, Guid? legalEntityId,
            HttpContext context, Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery,
            IPlatformNotificationInboxCapability inbox, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest(new { code = "security.csrf_invalid" });
            if (legalEntityId is not { } entityId) return Results.BadRequest(new { code = "platform.notification_legal_entity_required" });
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await HasAnyLegalEntityPermissionAsync(context, entityId, NotificationInboxPermissions, subjects, authorizer, cancellationToken)) return Results.Forbid();
            try
            {
                await inbox.MarkReadAsync(new(tenantId), actorId, membershipId, entityId,
                    request.NotificationIds, cancellationToken);
                return Results.NoContent();
            }
            catch (InvalidOperationException exception)
            {
                var status = exception.Message.EndsWith("denied", StringComparison.Ordinal) ? StatusCodes.Status403Forbidden
                    : exception.Message.EndsWith("not_found", StringComparison.Ordinal) ? StatusCodes.Status404NotFound
                    : StatusCodes.Status400BadRequest;
                return Results.Problem(statusCode: status, title: "Notifications could not be updated",
                    extensions: new Dictionary<string, object?> { ["code"] = exception.Message });
            }
        }).RequireAuthorization();
        group.MapGet("/notifications/preferences", async (Guid legalEntityId, HttpContext context,
            IPlatformNotificationPreferenceStore preferences, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, ICommunicationGateway communication,
            ICommunicationCredentialResolver credentials, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await HasAnyLegalEntityPermissionAsync(context, legalEntityId, NotificationInboxPermissions, subjects, authorizer, cancellationToken)) return Results.Forbid();
            try
            {
                var saved = await preferences.GetAsync(new(tenantId), membershipId, legalEntityId, cancellationToken);
                var availability = await GetNotificationChannelAvailabilityAsync(new TenantId(tenantId), legalEntityId, communication, credentials, cancellationToken);
                return Results.Ok(saved with { EmailAvailable = availability.Email, WhatsAppAvailable = availability.WhatsApp });
            }
            catch (InvalidOperationException exception) { return Results.Problem(statusCode: 403, title: "Notification preferences are unavailable", extensions: new Dictionary<string, object?> { ["code"] = exception.Message }); }
        }).RequireAuthorization();
        group.MapPut("/notifications/preferences", async (NotificationChannelPreferences request, Guid legalEntityId, HttpContext context,
            Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery, IPlatformNotificationPreferenceStore preferences,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, ICommunicationGateway communication,
            ICommunicationCredentialResolver credentials, CancellationToken cancellationToken) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest(new { code = "security.csrf_invalid" });
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            if (!await HasAnyLegalEntityPermissionAsync(context, legalEntityId, NotificationInboxPermissions, subjects, authorizer, cancellationToken)) return Results.Forbid();
            try
            {
                var availability = await GetNotificationChannelAvailabilityAsync(new TenantId(tenantId), legalEntityId, communication, credentials, cancellationToken);
                if (request.EmailEnabled && !availability.Email || request.WhatsAppEnabled && !availability.WhatsApp)
                    return Results.Conflict(new { code = "platform.notification_channel_unavailable" });
                var saved = await preferences.SaveAsync(new(tenantId), membershipId, legalEntityId, request, cancellationToken);
                return Results.Ok(saved with { EmailAvailable = availability.Email, WhatsAppAvailable = availability.WhatsApp });
            }
            catch (InvalidOperationException exception) { return Results.Problem(statusCode: 403, title: "Notification preferences could not be saved", extensions: new Dictionary<string, object?> { ["code"] = exception.Message }); }
        }).RequireAuthorization();
        group.MapPost("/notifications/devices", async (NotificationDeviceRegistration registration, HttpContext context,
            Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery, IPlatformNotificationDeviceRegistry devices, CancellationToken cancellationToken) =>
        {
            if (context.Request.Headers.Authorization.Count == 0 && !await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest(new { code = "security.csrf_invalid" });
            var identityClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue(OpenIddictConstants.Claims.Subject);
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !Guid.TryParse(context.User.FindFirstValue("mobile_session_id"), out var mobileSessionId) ||
                !Guid.TryParse(identityClaim, out var identityId)) return Results.Unauthorized();
            try { return Results.Ok(await devices.RegisterAsync(new(tenantId), identityId, membershipId, mobileSessionId, registration, cancellationToken)); }
            catch (InvalidOperationException exception)
            {
                var status = exception.Message.EndsWith("session_invalid", StringComparison.Ordinal) ? StatusCodes.Status401Unauthorized
                    : exception.Message.EndsWith("token_in_use", StringComparison.Ordinal) ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest;
                return Results.Problem(statusCode: status, title: "Device registration could not be saved", extensions: new Dictionary<string, object?> { ["code"] = exception.Message });
            }
        }).RequireAuthorization();
        group.MapDelete("/notifications/devices/{deviceId:guid}", async (Guid deviceId, HttpContext context,
            Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery, IPlatformNotificationDeviceRegistry devices, CancellationToken cancellationToken) =>
        {
            if (context.Request.Headers.Authorization.Count == 0 && !await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest(new { code = "security.csrf_invalid" });
            var identityClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue(OpenIddictConstants.Claims.Subject);
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !Guid.TryParse(identityClaim, out var identityId)) return Results.Unauthorized();
            var removed = await devices.RemoveAsync(new(tenantId), identityId, membershipId, deviceId, cancellationToken);
            return removed ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization();
        group.MapGet("/auth/csrf", (Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery, HttpContext context) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { token = tokens.RequestToken });
        });
        group.MapPost("/auth/login", async (LoginRequest request, HttpContext context, AuthenticationFlowService flow, CancellationToken cancellationToken) =>
        {
            var result = await flow.BeginAsync(request.Email, request.Password, cancellationToken);
            return await RenderAuthenticationResult(result, context);
        }).RequireRateLimiting("auth");
        group.MapPost("/auth/mfa/verify", async (MfaVerificationRequest request, HttpContext context, AuthenticationFlowService flow, CancellationToken cancellationToken) =>
        {
            var result = await flow.VerifyMfaAsync(request.ChallengeToken, request.Code, cancellationToken);
            return await RenderAuthenticationResult(result, context);
        }).RequireRateLimiting("auth");
        group.MapPost("/auth/password/change", async (ChangePasswordRequest request, HttpContext context, IIdentityStore store, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            if (!await HasFreshMfaAsync(context, new(identityId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            return await store.ChangePasswordAsync(new(identityId), request.CurrentPassword, request.NewPassword, cancellationToken)
                ? Results.NoContent()
                : Problem(StatusCodes.Status400BadRequest, "auth.password_change_failed", "Password change could not be completed");
        }).RequireAuthorization();
        group.MapPost("/auth/password/initial", async (InitialPasswordChangeRequest request, HttpContext context, AuthenticationFlowService flow, CancellationToken cancellationToken) =>
        {
            var result = await flow.ChangePasswordAsync(request.ChallengeToken, request.NewPassword, cancellationToken);
            return await RenderAuthenticationResult(result, context);
        }).RequireRateLimiting("auth");
        group.MapPost("/auth/mfa/enroll", async (HttpContext context, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            if (await mfa.IsEnabledAsync(new(identityId), cancellationToken) && !await HasFreshMfaAsync(context, new(identityId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var enrollment = await mfa.BeginEnrollmentAsync(new(identityId), policy, cancellationToken);
            return Results.Ok(new { enrollmentId = enrollment.EnrollmentId, enrollmentToken = enrollment.EnrollmentToken, secretBase32 = enrollment.SecretBase32, recoveryCodes = enrollment.RecoveryCodes });
        }).RequireAuthorization();
        group.MapPost("/auth/mfa/confirm", async (MfaEnrollmentConfirmationRequest request, HttpContext context, MfaCredentialManager mfa, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            return await mfa.ConfirmEnrollmentAsync(new(identityId), request.EnrollmentToken, request.Code, context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken) ? Results.NoContent() : Problem(StatusCodes.Status400BadRequest, "auth.mfa_enrollment_invalid", "Multi-factor enrollment could not be confirmed");
        }).RequireAuthorization();
        group.MapPost("/auth/mfa/step-up", async (MfaStepUpRequest request, HttpContext context, MfaCredentialManager mfa, ISessionService sessions, IMobileSessionService mobileSessions, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId) || !TryGetCurrentSessionScope(context, out var sessionId, out var tenantId, out var mobile)) return Results.Unauthorized();
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var proof = await mfa.VerifyStepUpAsync(new(identityId), request.Code, now, cancellationToken);
            if (proof is null || proof.IdentityId != new IdentityId(identityId) || proof.ExpiresAt <= now || proof.ExpiresAt - now > policy.MfaFreshness) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_failed", "Multi-factor verification could not be completed");
            var marked = mobile ? await mobileSessions.MarkMfaVerifiedAsync(sessionId, new(identityId), tenantId, now, cancellationToken) : await sessions.MarkMfaVerifiedAsync(sessionId, new(identityId), tenantId, now, cancellationToken);
            if (!marked) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_failed", "Multi-factor verification could not be completed");
            return Results.NoContent();
        }).WithMetadata(new AllowExpiredTenantAdministrator()).RequireAuthorization();
        group.MapPost("/auth/logout", async (HttpContext context, ISessionService sessions, IMobileSessionService mobileSessions,
            IPlatformNotificationDeviceRegistry devices, CancellationToken cancellationToken) =>
        {
            if (TryGetCurrentSessionScope(context, out var sessionId, out var tenantId, out var mobile))
            {
                if (mobile) { await devices.RevokeSessionAsync(tenantId.Value, sessionId, cancellationToken); await mobileSessions.RevokeAsync(sessionId, tenantId, cancellationToken); }
                else await sessions.RevokeAsync(sessionId, tenantId, cancellationToken);
            }
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapPost("/auth/sessions/revoke", async (HttpContext context, IIdentityStore store, IMobileSessionService mobileSessions,
            IPlatformNotificationDeviceRegistry devices, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            if (!await HasFreshMfaAsync(context, new(identityId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            await store.RevokeSessionsAsync(new(identityId), cancellationToken);
            await mobileSessions.RevokeAsync(new(identityId), cancellationToken);
            if (Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var deviceTenantId))
                await devices.RevokeIdentityAsync(deviceTenantId, identityId, cancellationToken);
            if (TryGetSessionScope(context, out var sessionId, out var tenantId)) await context.RequestServices.GetRequiredService<ISessionService>().RevokeAsync(sessionId, tenantId, cancellationToken);
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapPost("/session/activity", async (HttpContext context, ISessionService sessions, CancellationToken cancellationToken) =>
        {
            if (!TryGetSessionScope(context, out var sessionId, out var tenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            if (!await sessions.AcceptActivityAsync(sessionId, new(identityId), tenantId, cancellationToken)) return Results.Unauthorized();
            var session = await sessions.LoadAsync(sessionId, new(identityId), tenantId, cancellationToken);
            return session is null ? Results.Unauthorized() : Results.Ok(new { session.LastActivityAt, inactivityExpiresAt = session.ExpiresAt, session.ReauthenticationExpiresAt });
        }).RequireAuthorization();
        group.MapGet("/modules", (IModuleRegistry registry) => Results.Ok(registry.GetAll()));
        group.MapGet("/me/navigation-preferences", async (HttpContext context, IUserNavigationPreferencesStore preferences, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserScope(context, out var tenant, out var identity)) return Results.Unauthorized();
            return Results.Ok(await preferences.LoadAsync(tenant, identity, cancellationToken));
        }).RequireAuthorization();
        group.MapPut("/me/navigation-preferences/favorites", async (NavigationKeyRequest request, HttpContext context, IUserNavigationPreferencesStore preferences, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserScope(context, out var tenant, out var identity)) return Results.Unauthorized();
            if (!UserNavigationKey.IsValid(request.NavigationKey)) return Problem(StatusCodes.Status400BadRequest, "navigation.key_invalid", "The navigation item is invalid");
            await preferences.SetFavoriteAsync(tenant, identity, request.NavigationKey, true, cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapDelete("/me/navigation-preferences/favorites/{navigationKey}", async (string navigationKey, HttpContext context, IUserNavigationPreferencesStore preferences, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserScope(context, out var tenant, out var identity)) return Results.Unauthorized();
            if (!UserNavigationKey.IsValid(navigationKey)) return Problem(StatusCodes.Status400BadRequest, "navigation.key_invalid", "The navigation item is invalid");
            await preferences.SetFavoriteAsync(tenant, identity, navigationKey, false, cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapPost("/me/navigation-preferences/recent", async (NavigationKeyRequest request, HttpContext context, IUserNavigationPreferencesStore preferences, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserScope(context, out var tenant, out var identity)) return Results.Unauthorized();
            if (!UserNavigationKey.IsValid(request.NavigationKey)) return Problem(StatusCodes.Status400BadRequest, "navigation.key_invalid", "The navigation item is invalid");
            await preferences.RecordVisitAsync(tenant, identity, request.NavigationKey, cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapGet("/me/preferences", async (HttpContext context, IUserDisplayPreferencesStore preferences, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserScope(context, out var tenant, out var identity)) return Results.Unauthorized();
            return Results.Ok(await preferences.LoadAsync(tenant, identity, cancellationToken));
        }).RequireAuthorization();
        group.MapPatch("/me/preferences", async (UpdateUserDisplayPreferencesRequest request, HttpContext context, IUserDisplayPreferencesStore preferences, CancellationToken cancellationToken) =>
        {
            if (!TryGetUserScope(context, out var tenant, out var identity)) return Results.Unauthorized();
            if (!UserDisplayPreferenceRules.IsValid(request)) return Problem(StatusCodes.Status400BadRequest, "preferences.value_invalid", "One or more display preferences are invalid");
            await preferences.SaveAsync(tenant, identity, request, cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapGet("/session", (HttpContext context) => context.User.Identity?.IsAuthenticated == true ? Results.Ok(new { authenticated = true, tenantId = context.User.FindFirstValue("tenant_id") }) : Results.Unauthorized()).RequireAuthorization();
        adminGroup.MapGet("/session", async (HttpContext context, IControlPlaneOperatorAuthority authority, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            var permissions = await authority.LoadPermissionsAsync(identityId, cancellationToken);
            return permissions.Count == 0 ? Results.Forbid() : Results.Ok(new { operatorId = identityId, permissions });
        }).RequireAuthorization();
        var tenantCommercialGroup = group.MapGroup("/platform/tenant-commercial").RequireAuthorization();
        tenantCommercialGroup.MapGet("/subscription", async (HttpContext context, IControlPlaneCommercialService commercial, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out _)) return Results.Unauthorized();
            var tenant = new TenantId(tenantId);
            if (!await HasTenantPermissionAsync(context, tenant, "platform.tenancy.manage", subjects, authorizer, cancellationToken)) return Results.Forbid();
            return await commercial.LoadTenantSummaryAsync(tenantId, cancellationToken) is { } summary ? Results.Ok(summary with { TenantId = tenantId }) : Results.NotFound();
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces<ControlPlaneTenantCommercialSummary>(StatusCodes.Status200OK).Produces(StatusCodes.Status404NotFound);
        tenantCommercialGroup.MapGet("/contact", async (HttpContext context, IControlPlaneCustomerService customers, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId)) return Results.Unauthorized();
            if (!await HasTenantPermissionAsync(context, new TenantId(tenantId), "platform.tenancy.manage", subjects, authorizer, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.LoadTenantContactAsync(tenantId, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Results.NotFound(); }
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces<ControlPlaneCustomerSummary>(StatusCodes.Status200OK).Produces(StatusCodes.Status404NotFound);
        tenantCommercialGroup.MapPut("/contact", async (UpdateControlPlaneTenantContactRequest request, HttpContext context, IControlPlaneCustomerService customers, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            var tenant = new TenantId(tenantId);
            if (!await HasTenantPermissionAsync(context, tenant, "platform.tenancy.manage", subjects, authorizer, cancellationToken) || !await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.UpdateTenantContactAsync(actorId, tenantId, request, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "Company contact could not be updated"); }
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces<ControlPlaneCustomerSummary>(StatusCodes.Status200OK).Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status409Conflict);
        tenantCommercialGroup.MapGet("/{tenantId:guid}/exports", async (Guid tenantId, int? limit, HttpContext context, ITenantDataExportOrchestrator exports, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var actorTenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out _)) return Results.Unauthorized();
            if (actorTenantId != tenantId || !await HasTenantPermissionAsync(context, new TenantId(tenantId), "platform.tenancy.manage", subjects, authorizer, cancellationToken)) return Results.Forbid();
            return Results.Ok(await exports.ListAsync(new(tenantId), limit ?? 10, cancellationToken));
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces<IReadOnlyList<TenantDataExportJob>>(StatusCodes.Status200OK).Produces(StatusCodes.Status403Forbidden);
        tenantCommercialGroup.MapPost("/{tenantId:guid}/exports", async (Guid tenantId, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, HttpContext context, ITenantDataExportOrchestrator exports, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var actorTenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (actorTenantId != tenantId || !await HasTenantPermissionAsync(context, new TenantId(tenantId), "platform.tenancy.manage", subjects, authorizer, cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try { return Results.Ok(await exports.RequestAsync(new(tenantId), actorId, idempotencyKey ?? string.Empty, cancellationToken)); }
            catch (TenantDataExportException exception) { return exception.Conflict ? Problem(StatusCodes.Status409Conflict, exception.Code, "The export request changed; use a new idempotency key") : Problem(StatusCodes.Status400BadRequest, exception.Code, "The export request is invalid or unavailable"); }
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces<TenantDataExportJob>(StatusCodes.Status200OK).Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status409Conflict);
        tenantCommercialGroup.MapGet("/{tenantId:guid}/exports/{exportId:guid}", async (Guid tenantId, Guid exportId, HttpContext context, ITenantDataExportOrchestrator exports, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var actorTenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (actorTenantId != tenantId || !await HasTenantPermissionAsync(context, new TenantId(tenantId), "platform.tenancy.manage", subjects, authorizer, cancellationToken)) return Results.Forbid();
            return await exports.GetAsync(new(tenantId), actorId, exportId, cancellationToken) is { } job ? Results.Ok(job) : Results.NotFound();
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces<TenantDataExportJob>(StatusCodes.Status200OK).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);
        tenantCommercialGroup.MapGet("/{tenantId:guid}/exports/{exportId:guid}/download", async (Guid tenantId, Guid exportId, HttpContext context, ITenantDataExportOrchestrator exports, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var actorTenantId) || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (actorTenantId != tenantId || !await HasTenantPermissionAsync(context, new TenantId(tenantId), "platform.tenancy.manage", subjects, authorizer, cancellationToken)) return Results.Forbid();
            var stream = await exports.OpenDownloadAsync(new(tenantId), actorId, exportId, cancellationToken);
            return stream is null ? Results.NotFound() : Results.File(stream, "application/zip", $"customer-export-{exportId:N}.zip");
        }).WithMetadata(new AllowExpiredTenantAdministrator()).Produces(StatusCodes.Status200OK).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);
        adminGroup.MapGet("/dashboard", async (HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneDashboard dashboard, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.dashboard.read", cancellationToken)) return Results.Forbid();
            return Results.Ok(await dashboard.LoadAsync(cancellationToken));
        }).Produces<ControlPlaneDashboardSnapshot>(StatusCodes.Status200OK).Produces(StatusCodes.Status403Forbidden).RequireAuthorization();
        adminGroup.MapGet("/alerts", async (int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorAlerts alerts, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if ((await authority.LoadPermissionsAsync(operatorId, cancellationToken)).Count == 0) return Results.Forbid();
            try { return Results.Ok(await alerts.ListAsync(operatorId, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Alert filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/alerts/{alertId:guid}/read", async (Guid alertId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorAlerts alerts, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if ((await authority.LoadPermissionsAsync(operatorId, cancellationToken)).Count == 0) return Results.Forbid();
            return await alerts.MarkReadAsync(operatorId, alertId, cancellationToken) ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization();
        adminGroup.MapPost("/operators", async (CreateControlPlaneOperatorRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IUserAccountAdminStore users, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            var managingTenantId = await authority.LoadManagingTenantAsync(actorId, cancellationToken);
            if (managingTenantId is null) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken))
                return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.EmailPrefix) || request.PermissionCodes is not { Length: > 0 } || request.PermissionCodes.Any(string.IsNullOrWhiteSpace) || request.Reason is null || request.Reason.Trim().Length is < 1 or > 500)
                return Problem(StatusCodes.Status400BadRequest, "control_plane.operator_request_invalid", "Operator details are invalid");
            try
            {
                var created = await users.CreateControlPlaneOperatorAsync(new TenantId(managingTenantId.Value), actorId, request.Name, request.EmailPrefix, request.PermissionCodes, request.Reason, cancellationToken);
                return Results.Created($"/api/v1/admin/operators/{created.User.Id:D}", new { created.User.Id, created.User.Name, created.User.Email, created.TemporaryPassword, version = 1L, status = "Active", permissionCodes = request.PermissionCodes.Select(code => code.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(), assignmentPending = false });
            }
            catch (ArgumentException exception) when (exception.Message is "identity.email_prefix_invalid" or "identity.name_invalid") { return Problem(StatusCodes.Status400BadRequest, exception.Message, "Operator details are invalid"); }
            catch (InvalidOperationException exception) when (exception.Message is "identity.email_prefix_already_used" or "identity.user_limit_reached" or "identity.entitlement_unavailable" or "tenant.unavailable") { return Problem(StatusCodes.Status409Conflict, exception.Message, "Operator identity could not be created"); }
            catch (PostgresException exception) when (exception.SqlState == "42501") { return Results.Forbid(); }
            catch (PostgresException exception) when (exception.SqlState == "22023") { return Problem(StatusCodes.Status400BadRequest, exception.MessageText, "Operator details are invalid"); }
            catch (PostgresException exception) when (exception.SqlState == "40001") { return Problem(StatusCodes.Status409Conflict, "control_plane.operator_version_conflict", "The operator authority changed; refresh and retry"); }
        }).Produces(StatusCodes.Status201Created).Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status409Conflict).RequireAuthorization();
        adminGroup.MapPut("/operators/{identityId:guid}/permissions", async (Guid identityId, ControlPlaneOperatorPermissionsRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorIdentityId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorIdentityId, "control_plane.operator.manage", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorIdentityId), mfa, policy, cancellationToken))
                return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            if (identityId == Guid.Empty || request.ExpectedVersion < 0 || request.PermissionCodes is null || request.Reason is null || request.Reason.Trim().Length is < 1 or > 500 || request.Status is not ("Active" or "Suspended" or "Revoked"))
                return Problem(StatusCodes.Status400BadRequest, "control_plane.operator_request_invalid", "The operator change is invalid");
            try
            {
                var version = await authority.SetPermissionsAsync(actorIdentityId, identityId, request.ExpectedVersion, request.PermissionCodes, request.Status, request.Reason, cancellationToken);
                return Results.Ok(new { operatorId = identityId, version, status = request.Status, permissions = request.PermissionCodes.Select(permission => permission.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() });
            }
            catch (PostgresException exception) when (exception.SqlState == "42501") { return Results.Forbid(); }
            catch (PostgresException exception) when (exception.SqlState == "P0002") { return Results.NotFound(); }
            catch (PostgresException exception) when (exception.SqlState == "40001") { return Problem(StatusCodes.Status409Conflict, string.Equals(exception.MessageText, "control_plane.last_operator_admin_protected", StringComparison.Ordinal) ? "control_plane.last_operator_admin_protected" : "control_plane.operator_version_conflict", "The operator changed or is the last active administrator; refresh and retry"); }
            catch (PostgresException exception) when (exception.SqlState == "22023") { return Problem(StatusCodes.Status400BadRequest, exception.MessageText, "The operator change is invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/operations/jobs/control-plane-expiry", async (HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperations operations, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.operations.read", cancellationToken)) return Results.Forbid();
            var jobStatus = await operations.LoadJobStatusAsync("control-plane-expiry", cancellationToken);
            return jobStatus is null ? Results.NoContent() : Results.Ok(jobStatus);
        }).Produces<ControlPlaneJobStatus>(StatusCodes.Status200OK).Produces(StatusCodes.Status204NoContent).RequireAuthorization();
        adminGroup.MapGet("/operators", async (string? search, string? status, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorDirectory directory, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.operator.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await directory.ListAsync(operatorId, search, status, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.operator_filter_invalid", "The operator filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/operators/history", async (Guid? targetIdentityId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorDirectory directory, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.operator.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await directory.ListHistoryAsync(operatorId, targetIdentityId, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.operator_filter_invalid", "The operator history filters are invalid"); }
        }).Produces<ControlPlaneOperatorHistoryPage>(StatusCodes.Status200OK).RequireAuthorization();
        adminGroup.MapGet("/operators/identity-candidates", async (string? search, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorDirectory directory, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.operator.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await directory.ListCandidatesAsync(actorId, search, page ?? 1, pageSize ?? 20, cancellationToken)); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.operator_filter_invalid", "The identity filters are invalid"); }
        }).Produces<ControlPlaneOperatorCandidatePage>(StatusCodes.Status200OK).RequireAuthorization();
        adminGroup.MapGet("/operators/assignees", async (string? search, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorDirectory directory, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            var perms = await authority.LoadPermissionsAsync(operatorId, cancellationToken);
            if (!perms.Any(p => p is "control_plane.customer.assign" or "control_plane.customer.read" or "control_plane.inquiry.read" or "control_plane.collection.read" or "control_plane.support.read" or "control_plane.operator.manage"))
                return Results.Forbid();
            try { return Results.Ok(await directory.ListAssigneesAsync(operatorId, search, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.operator_filter_invalid", "The operator filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/operators/{identityId:guid}/display", async (Guid identityId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneOperatorDirectory directory, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            var perms = await authority.LoadPermissionsAsync(operatorId, cancellationToken);
            if (!perms.Any(p => p is "control_plane.customer.assign" or "control_plane.customer.read" or "control_plane.inquiry.read" or "control_plane.collection.read" or "control_plane.support.read" or "control_plane.operator.manage"))
                return Results.Forbid();
            var assignee = await directory.GetAssigneeAsync(operatorId, identityId, cancellationToken);
            return assignee is null ? Results.NotFound() : Results.Ok(assignee);
        }).RequireAuthorization();
        adminGroup.MapPost("/provisioning", async ([FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, ControlPlaneProvisioningRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneProvisioning provisioning, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.provisioning.create", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken))
                return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            ControlPlaneProvisioningOperation? operation = null;
            try
            {
                operation = await provisioning.CreateAsync(actorId, idempotencyKey ?? string.Empty, request, cancellationToken);
                var completed = await provisioning.ExecuteAsync(actorId, operation.Id, request, cancellationToken);
                return Results.Ok(completed);
            }
            catch (ControlPlaneProvisioningException exception) when (exception.Code == "control_plane.customer_not_found")
            { return Problem(StatusCodes.Status404NotFound, exception.Code, "Customer was not found"); }
            catch (ControlPlaneProvisioningException exception) when (exception.Conflict)
            { return Results.Conflict(new { code = exception.Code, operationId = (Guid?)null }); }
            catch (ControlPlaneProvisioningException exception) when (exception.Code is "control_plane.provisioning_request_invalid" or "control_plane.timezone_invalid" or "control_plane.locale_invalid" or "control_plane.administrator_email_invalid")
            { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Company setup details need correction"); }
            catch (ControlPlaneProvisioningException exception)
            { return Results.Conflict(new { code = exception.Code, operationId = operation?.Id }); }
            catch (PostgresException exception) when (exception.SqlState is "23505" or "23503")
            { return Results.Conflict(new { code = "control_plane.provisioning_business_conflict", operationId = operation?.Id }); }
        }).RequireAuthorization();
        adminGroup.MapGet("/provisioning/{operationId:guid}", async (Guid operationId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneProvisioning provisioning, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.provisioning.read", cancellationToken)) return Results.Forbid();
            return await provisioning.LoadAsync(operationId, cancellationToken) is { } operation ? Results.Ok(operation) : Results.NotFound();
        }).RequireAuthorization();
        adminGroup.MapPost("/provisioning/{operationId:guid}/retry", async (Guid operationId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneProvisioning provisioning, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.provisioning.retry", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken))
                return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try { return Results.Ok(await provisioning.RetryAsync(actorId, operationId, cancellationToken)); }
            catch (ControlPlaneProvisioningException exception) { return Results.Conflict(new { code = exception.Code }); }
        }).RequireAuthorization();
        adminGroup.MapPost("/provisioning/{operationId:guid}/administrator/credential-reset", async (Guid operationId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneProvisioning provisioning, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.provisioning.retry", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken))
                return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try { return Results.Ok(new { temporaryPassword = await provisioning.ResetAdministratorCredentialAsync(operationId, cancellationToken) }); }
            catch (ControlPlaneProvisioningException exception) { return Problem(StatusCodes.Status409Conflict, exception.Code, "Administrator credential recovery is unavailable"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/customers", async (string? search, string? stage, string? status, Guid? assignedOperatorId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.read", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.ListAsync(search, stage, status, assignedOperatorId, page ?? 1, pageSize ?? 25, actorId, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Customer filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/inquiries", async (string? search, string? requestType, string? stage, Guid? assignedOperatorId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneInquiryService inquiries, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.inquiry.read", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await inquiries.ListAsync(search, requestType, stage, assignedOperatorId, page ?? 1, pageSize ?? 25, actorId, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Inquiry filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/plans", async (bool? active, string? visibility, bool? publishedOnly, string? search, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.plan.read", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.ListAdminPlansAsync(active, visibility, publishedOnly, search, page ?? 1, pageSize ?? 100, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Plan filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/plans/{planId:guid}", async (Guid planId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.plan.read", cancellationToken)) return Results.Forbid();
            return await commercial.LoadPlanAsync(planId, cancellationToken) is { } plan ? Results.Ok(plan) : Results.NotFound();
        }).RequireAuthorization();
        adminGroup.MapGet("/plans/{planId:guid}/versions/{version:int}", async (Guid planId, int version, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.plan.read", cancellationToken)) return Results.Forbid();
            try { var result = await commercial.LoadPlanVersionAsync(planId, version, cancellationToken); return result is null ? Results.NotFound() : Results.Ok(result); }
            catch (ControlPlaneCommercialException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "The package version is invalid"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/plans", async (SaveControlPlanePlanRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.plan.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.SavePlanAsync(operatorId, null, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The package could not be saved"); }
        }).RequireAuthorization();
        adminGroup.MapPut("/plans/{planId:guid}", async (Guid planId, SaveControlPlanePlanRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.plan.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.SavePlanAsync(operatorId, planId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The package could not be saved"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/plans/{planId:guid}/publish", async (Guid planId, ControlPlaneExpectedVersionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.plan.publish", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.PublishPlanAsync(operatorId, planId, request.ExpectedVersion, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The package could not be published"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/trials", async (string? status, Guid? customerId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.trial.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.ListTrialsAsync(status, customerId, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Trial filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/trial-settings", async (HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.trial.manage", cancellationToken)) return Results.Forbid();
            return Results.Ok(await commercial.LoadTrialSettingsAsync(cancellationToken));
        }).RequireAuthorization();
        adminGroup.MapPut("/trial-settings", async (SetControlPlaneTrialSettingsRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.trial.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.SetTrialSettingsAsync(operatorId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "Trial settings are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/trials/{trialId:guid}/extend", async (Guid trialId, ExtendControlPlaneTrialRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.trial.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.ExtendTrialAsync(operatorId, trialId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The trial could not be extended"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/trials/{trialId:guid}/end", async (Guid trialId, EndControlPlaneTrialRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.trial.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.EndTrialAsync(operatorId, trialId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The trial could not be ended"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/trials/{trialId:guid}/convert", async (Guid trialId, ConvertControlPlaneTrialRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.ConvertTrialAsync(operatorId, trialId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The trial could not be converted"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/subscriptions", async (string? status, Guid? customerId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.read", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.ListSubscriptionsAsync(status, customerId, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Subscription filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/subscriptions/{subscriptionId:guid}", async (Guid subscriptionId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.read", cancellationToken) &&
                !await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.read", cancellationToken))
                return Results.Forbid();
            var subscription = await commercial.GetSubscriptionAsync(subscriptionId, cancellationToken);
            return subscription is null ? Results.NotFound() : Results.Ok(subscription);
        }).RequireAuthorization();
        adminGroup.MapPost("/trials", async (IssueControlPlaneTrialRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.trial.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.IssueTrialAsync(operatorId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The trial could not be issued"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions", async (IssueControlPlaneSubscriptionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.IssueSubscriptionAsync(operatorId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The subscription could not be issued"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/suspend", async (Guid subscriptionId, TransitionControlPlaneSubscriptionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.TransitionSubscriptionAsync(operatorId, subscriptionId, request.ExpectedVersion, "Suspended", request.Reason, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The subscription could not be suspended"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/reinstate", async (Guid subscriptionId, TransitionControlPlaneSubscriptionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.TransitionSubscriptionAsync(operatorId, subscriptionId, request.ExpectedVersion, "Active", request.Reason, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The subscription could not be reinstated"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/end", async (Guid subscriptionId, TransitionControlPlaneSubscriptionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await commercial.TransitionSubscriptionAsync(operatorId, subscriptionId, request.ExpectedVersion, "Ended", request.Reason, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The subscription could not be ended"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/renewals", async (Guid subscriptionId, RenewControlPlaneSubscriptionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try { return Results.Ok(await commercial.RenewSubscriptionAsync(operatorId, subscriptionId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The subscription could not be renewed"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/amendments", async (Guid subscriptionId, AmendControlPlaneSubscriptionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCommercialService commercial, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.subscription.manage", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try { return Results.Ok(await commercial.AmendSubscriptionAsync(operatorId, subscriptionId, request, cancellationToken)); }
            catch (ControlPlaneCommercialException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The subscription could not be amended"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/collections/reminder-policy", async (HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneReminderPolicy reminders, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.manage", cancellationToken)) return Results.Forbid();
            var current = await reminders.LoadAsync(cancellationToken);
            return Results.Ok(current ?? new ControlPlaneReminderPolicy([0], [], 0, Guid.Empty, DateTimeOffset.MinValue));
        }).Produces<ControlPlaneReminderPolicy>(StatusCodes.Status200OK).RequireAuthorization();
        adminGroup.MapPut("/collections/reminder-policy", async (SetControlPlaneReminderPolicyRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneReminderPolicy reminders, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.manage", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try { return Results.Ok(await reminders.SaveAsync(operatorId, request, cancellationToken)); }
            catch (ControlPlaneCollectionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The reminder policy could not be saved"); }
        }).Produces<ControlPlaneReminderPolicy>(StatusCodes.Status200OK).RequireAuthorization();
        adminGroup.MapGet("/collections", async (string? status, DateTimeOffset? dueBefore, string? currencyCode, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCollections collections, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.read", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await collections.ListAsync(status, dueBefore, currencyCode, page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ControlPlaneCollectionException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Collection filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/subscriptions/{subscriptionId:guid}/collections", async (Guid subscriptionId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCollections collections, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.read", cancellationToken)) return Results.Forbid();
            var detail = await collections.LoadAsync(subscriptionId, cancellationToken);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/installments", async (Guid subscriptionId, CollectionScheduleRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCollections collections, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await collections.CreateScheduleAsync(operatorId, subscriptionId, request.Installments, cancellationToken)); }
            catch (ControlPlaneCollectionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The schedule could not be saved"); }
        }).RequireAuthorization();
        adminGroup.MapPut("/subscriptions/{subscriptionId:guid}/installments", async (Guid subscriptionId, AmendCollectionScheduleRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCollections collections, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await collections.AmendScheduleAsync(operatorId, subscriptionId, request, cancellationToken)); }
            catch (ControlPlaneCollectionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The schedule could not be amended"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/subscriptions/{subscriptionId:guid}/receipts", async (Guid subscriptionId, RecordCollectionReceiptRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCollections collections, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await collections.RecordReceiptAsync(operatorId, subscriptionId, request, cancellationToken)); }
            catch (ControlPlaneCollectionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The receipt could not be recorded"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/receipts/{receiptId:guid}/reversals", async (Guid receiptId, ControlPlaneReceiptReversalRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCollections collections, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.collection.correct", cancellationToken)) return Results.Forbid();
            try { await collections.ReverseReceiptAsync(operatorId, receiptId, request.ExpectedVersion, request.Reason, cancellationToken); return Results.NoContent(); }
            catch (ControlPlaneCollectionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The receipt could not be reversed"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/tenants/{tenantId:guid}/access-restriction", async (Guid tenantId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneAccessRestrictionService restrictions, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.access.restrict", cancellationToken)) return Results.Forbid();
            var restriction = await restrictions.LoadAsync(tenantId, cancellationToken);
            return restriction is null ? Results.NoContent() : Results.Ok(restriction);
        }).Produces(StatusCodes.Status204NoContent).RequireAuthorization();
        adminGroup.MapGet("/tenants/{tenantId:guid}/support-access", async (Guid tenantId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, ISupportAccessWorkflow supportAccess, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.support.read", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(new { accessScope = "customer_support_cases", permissions = CustomerSupportReadPermissions, grants = await supportAccess.ListAsync(new TenantId(tenantId), page ?? 1, pageSize ?? 25, cancellationToken) }); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.support_access_filter_invalid", "The support access filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/customers/{customerId:guid}/support-cases", async (Guid customerId, Guid grantId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, ISupportAccessWorkflow supportAccess, ISupportControlPlaneReadCapability supportRead, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.support.read", cancellationToken)) return Results.Forbid();
            if (!await mfa.IsEnabledAsync(new(operatorId), cancellationToken) || !await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var profile = await customers.LoadAsync(customerId, cancellationToken);
            if (profile is null) return Results.NotFound();
            var tenantId = profile.Subscriptions.Count > 0 ? profile.Subscriptions[0].TenantId
                : profile.Trials.Count > 0 ? profile.Trials[0].TenantId : (Guid?)null;
            if (tenantId is null) return Results.NotFound();
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            if (!await supportAccess.CanAccessAsync(new(tenantId.Value), grantId, operatorId, new(new(operatorId), now.Add(policy.MfaFreshness)), cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await supportRead.ListCustomerCasesAsync(new(tenantId.Value), page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.support_filter_invalid", "The support history filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/tenants/{tenantId:guid}/support-access", async (Guid tenantId, ControlPlaneSupportAccessRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, ISupportAccessWorkflow supportAccess, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.support.read", cancellationToken)) return Results.Forbid();
            if (!await mfa.IsEnabledAsync(new(operatorId), cancellationToken) || !await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var proof = new MfaStepUpProof(new(operatorId), now.Add(policy.MfaFreshness));
            try
            {
                var grant = await supportAccess.RequestAsync(new(tenantId), operatorId, request.Reason, request.ExpiresAt, proof, cancellationToken);
                return Results.Created($"/api/v1/admin/tenants/{tenantId:D}/support-access/{grant.Id:D}", new { grant, accessScope = "customer_support_cases", permissions = CustomerSupportReadPermissions });
            }
            catch (ArgumentException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Message, "The support access request is invalid"); }
            catch (InvalidOperationException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Message, "The support access duration is invalid"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/tenants/{tenantId:guid}/support-access/{grantId:guid}/approve", async (Guid tenantId, Guid grantId, HttpContext context, IControlPlaneOperatorAuthority authority, ISupportAccessWorkflow supportAccess, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.operator.manage", cancellationToken)) return Results.Forbid();
            if (!await mfa.IsEnabledAsync(new(operatorId), cancellationToken) || !await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var proof = new MfaStepUpProof(new(operatorId), now.Add(policy.MfaFreshness));
            var grant = await supportAccess.ApproveAsync(new(tenantId), grantId, operatorId, proof, cancellationToken);
            return grant is null ? Problem(StatusCodes.Status409Conflict, "control_plane.support_approval_conflict", "The request is expired, changed or requires another approver") : Results.Ok(new { grant, accessScope = "customer_support_cases", permissions = CustomerSupportReadPermissions });
        }).RequireAuthorization();
        adminGroup.MapPost("/tenants/{tenantId:guid}/support-access/{grantId:guid}/revoke", async (Guid tenantId, Guid grantId, HttpContext context, IControlPlaneOperatorAuthority authority, ISupportAccessWorkflow supportAccess, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.operator.manage", cancellationToken)) return Results.Forbid();
            if (!await mfa.IsEnabledAsync(new(operatorId), cancellationToken) || !await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var proof = new MfaStepUpProof(new(operatorId), now.Add(policy.MfaFreshness));
            return await supportAccess.RevokeAsync(new(tenantId), grantId, operatorId, proof, cancellationToken) ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization();
        adminGroup.MapGet("/tenants/{tenantId:guid}/support-cases", async (Guid tenantId, Guid grantId, int? page, int? pageSize, HttpContext context, IControlPlaneOperatorAuthority authority, ISupportAccessWorkflow supportAccess, ISupportControlPlaneReadCapability supportRead, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.support.read", cancellationToken)) return Results.Forbid();
            if (!await mfa.IsEnabledAsync(new(operatorId), cancellationToken) || !await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            if (!await supportAccess.CanAccessAsync(new(tenantId), grantId, operatorId, new(new(operatorId), now.Add(policy.MfaFreshness)), cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await supportRead.ListCustomerCasesAsync(new(tenantId), page ?? 1, pageSize ?? 25, cancellationToken)); }
            catch (ArgumentOutOfRangeException) { return Problem(StatusCodes.Status400BadRequest, "control_plane.support_filter_invalid", "The support history filters are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/tenants/{tenantId:guid}/support-cases/{caseId:guid}", async (Guid tenantId, Guid caseId, Guid grantId, HttpContext context, IControlPlaneOperatorAuthority authority, ISupportAccessWorkflow supportAccess, ISupportControlPlaneReadCapability supportRead, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.support.read", cancellationToken)) return Results.Forbid();
            if (!await mfa.IsEnabledAsync(new(operatorId), cancellationToken) || !await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            if (!await supportAccess.CanAccessAsync(new(tenantId), grantId, operatorId, new(new(operatorId), now.Add(policy.MfaFreshness)), cancellationToken)) return Results.Forbid();
            return await supportRead.GetCustomerCaseAsync(new(tenantId), caseId, cancellationToken) is { } details ? Results.Ok(details) : Results.NotFound();
        }).RequireAuthorization();
        adminGroup.MapGet("/tenants/{tenantId:guid}/setup-readiness", async (Guid tenantId, HttpContext context, IControlPlaneOperatorAuthority authority, IPlatformAdminSurfaceStore surface, IIdentityStore identities, IEntitlementSnapshotStore snapshots, IEntitlementVerifier verifier, ILedgerAccountingWorkspaceCapabilities ledger, IFinanceBaseCapabilities financeBase, IDirectoryCapabilities directory, ICatalogCapabilities catalog, IInventoryCapabilities inventory, IBankingTreasuryAccountCapability banking, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(operatorId, "control_plane.provisioning.read", cancellationToken)) return Results.Forbid();
            var tenant = new TenantId(tenantId);
            var organization = await surface.LoadTenantContextAsync(tenant, cancellationToken);
            if (organization is null) return Results.NotFound();
            var moduleInstances = await surface.ListModuleInstancesAsync(tenant, 0, 100, cancellationToken);
            var entitlement = await snapshots.LoadLatestAsync(tenant, cancellationToken);
            var platformSetup = await surface.LoadSetupFactsAsync(tenant, cancellationToken);
            var identitySetup = await identities.LoadSetupFactsAsync(tenant, cancellationToken);
            var grantedModules = entitlement is not null && verifier.Verify(entitlement)
                ? entitlement.Modules.ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tradeRequired = grantedModules.Overlaps(["sales", "purchasing", "inventory", "invoicing", "banking"]);
            var numberingRequired = grantedModules.Overlaps(["sales", "purchasing", "invoicing"]);
            var setupReadinessByEntity = new List<object>();
            var ledgerReadiness = new List<object>();
            foreach (var entity in organization.LegalEntities)
            {
                var ledgerOwner = await OwnerReadinessAsync("ledger", tradeRequired, entity.Id, async ct =>
                {
                    var value = await ledger.GetReadinessAsync(tenant, new(entity.Id), ct);
                    return (value.State == "Ready", 1, value.BlockingReasons);
                }, cancellationToken);
                ledgerReadiness.Add(ledgerOwner);
                var rows = new List<object>
                {
                    ledgerOwner,
                    await OwnerReadinessAsync("finbase", tradeRequired, entity.Id, async ct =>
                    {
                        var value = await financeBase.GetSetupReadinessAsync(tenant, new(entity.Id), ct);
                        return (value.Ready, value.ConfiguredRecordCount, value.Missing);
                    }, cancellationToken),
                    await OwnerReadinessAsync("directory", grantedModules.Overlaps(["sales", "purchasing"]), entity.Id, async ct =>
                    {
                        var value = await directory.GetSetupReadinessAsync(tenant, entity.Id, ct);
                        return (value.Ready, value.ConfiguredRecordCount, value.Missing);
                    }, cancellationToken),
                    await OwnerReadinessAsync("catalog", grantedModules.Overlaps(["sales", "purchasing", "inventory"]), entity.Id, async ct =>
                    {
                        var value = await catalog.GetSetupReadinessAsync(tenant, entity.Id, ct);
                        return (value.Ready, value.ConfiguredRecordCount, value.Missing);
                    }, cancellationToken),
                    await OwnerReadinessAsync("inventory", grantedModules.Contains("inventory") || grantedModules.Contains("purchasing"), entity.Id, async ct =>
                    {
                        var value = await inventory.GetSetupReadinessAsync(tenant.Value, entity.Id, ct);
                        return (value.Ready, value.ConfiguredRecordCount, value.Missing);
                    }, cancellationToken),
                    await OwnerReadinessAsync("banking", grantedModules.Contains("banking"), entity.Id, async ct =>
                    {
                        var value = await banking.GetSetupReadinessAsync(tenant, entity.Id, ct);
                        return (value.Ready, value.ConfiguredRecordCount, value.Missing);
                    }, cancellationToken)
                };
                setupReadinessByEntity.Add(new { legalEntityId = entity.Id, owners = rows });
            }
            return Results.Ok(new
            {
                tenant = new { organization.TenantId, organization.Slug, organization.DisplayName, organization.Status },
                organizationReady = organization.LegalEntities.Count > 0 && organization.Branches.Count > 0,
                legalEntityCount = organization.LegalEntities.Count,
                branchCount = organization.Branches.Count,
                setupReadiness = new
                {
                    company = new { applicability = "Required", status = organization.Status == "Active" && organization.LegalEntities.Count > 0 && organization.Branches.Count > 0 ? "RequiredComplete" : "RequiredIncomplete", evidenceOwner = "platform" },
                    identityMembership = new { applicability = "Required", status = platformSetup.ActiveMembershipCount > 0 ? "RequiredComplete" : "RequiredIncomplete", activeMembershipCount = platformSetup.ActiveMembershipCount, evidenceOwner = "platform" },
                    identity = new { applicability = "Required", status = identitySetup.CredentialReadyAdministratorCount > 0 ? "RequiredComplete" : "RequiredIncomplete", activeAdministratorCount = identitySetup.ActiveAdministratorCount, credentialReadyAdministratorCount = identitySetup.CredentialReadyAdministratorCount, missing = identitySetup.CredentialReadyAdministratorCount > 0 ? Array.Empty<string>() : MissingAdministratorCredential, evidenceOwner = "identity" },
                    numbering = new { applicability = numberingRequired ? "Required" : "Optional", status = numberingRequired ? platformSetup.DocumentSequenceCount > 0 ? "RequiredComplete" : "RequiredIncomplete" : "Optional", configuredSequenceCount = platformSetup.DocumentSequenceCount, evidenceOwner = "platform" },
                    platformSettings = new { applicability = "Optional", status = "Optional", configuredSettingCount = platformSetup.ConfiguredSettingCount, evidenceOwner = "platform" },
                    ledger = ledgerReadiness,
                    byLegalEntity = setupReadinessByEntity
                },
                moduleInstances,
                entitlement = entitlement is null ? null : new { entitlement.SnapshotVersion, entitlement.IssuedAt, entitlement.ValidUntil, isValid = verifier.Verify(entitlement), modules = entitlement.Modules.Order(StringComparer.Ordinal), features = entitlement.Features.Order(StringComparer.Ordinal), entitlement.Limits }
            });
        }).RequireAuthorization();
        adminGroup.MapPut("/tenants/{tenantId:guid}/access-restriction", async (Guid tenantId, SetControlPlaneAccessRestrictionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneAccessRestrictionService restrictions, ISupportAccessWorkflow supportAccess, ISessionService sessions, IMobileSessionService mobileSessions, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId)) return Results.Unauthorized();
            var permission = request.Blocked ? "control_plane.access.restrict" : "control_plane.access.restore";
            if (!await authority.IsAuthorizedAsync(operatorId, permission, cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            try
            {
                var restriction = await restrictions.SetAsync(operatorId, tenantId, request, cancellationToken);
                var revokedWebSessions = request.Blocked ? await sessions.RevokeTenantAsync(new(tenantId), "tenant_access_blocked", cancellationToken) : 0;
                var revokedMobileSessions = request.Blocked ? await mobileSessions.RevokeTenantAsync(new(tenantId), "tenant_access_blocked", cancellationToken) : 0;
                var revokedSupportGrants = request.Blocked ? await supportAccess.RevokeAllAsync(new(tenantId), operatorId, "Tenant administrative access blocked", cancellationToken) : 0;
                return Results.Ok(new { restriction, revokedWebSessions, revokedMobileSessions, revokedSupportGrants });
            }
            catch (ControlPlaneAccessRestrictionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The access restriction could not be changed"); }
        }).RequireAuthorization();
        publicGroup.MapGet("/plans", async (IControlPlaneCommercialService commercial, CancellationToken cancellationToken) => Results.Ok((await commercial.ListPlansAsync(false, cancellationToken)).Select(plan => new { nameEn = plan.Name, nameAr = plan.NameAr, descriptionEn = plan.DescriptionEn, descriptionAr = plan.DescriptionAr, plan.Price, plan.CurrencyCode, plan.PeriodUnit, plan.PeriodCount, plan.DisplayOrder })));
        adminGroup.MapPost("/customers", async (CreateControlPlaneCustomerRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.create", cancellationToken)) return Results.Forbid();
            try
            {
                var customer = await customers.CreateAsync(actorId, request, cancellationToken);
                return Results.Created($"/api/v1/admin/customers/{customer.Id}", customer);
            }
            catch (ControlPlaneInquiryException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Code, "Customer details are invalid"); }
        }).RequireAuthorization();
        adminGroup.MapGet("/customers/{customerId:guid}", async (Guid customerId, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.read", cancellationToken)) return Results.Forbid();
            return await customers.LoadAsync(customerId, cancellationToken) is { } profile ? Results.Ok(profile) : Results.NotFound();
        }).Produces<ControlPlaneCustomerProfile>(StatusCodes.Status200OK).Produces(StatusCodes.Status404NotFound).RequireAuthorization();
        adminGroup.MapPost("/customers/{customerId:guid}/activities", async (Guid customerId, ControlPlaneActivityRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.AddActivityAsync(actorId, customerId, request.ExpectedVersion, request.ActivityType, request.Note, request.FollowUpAt, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The activity could not be saved"); }
        }).RequireAuthorization();
        adminGroup.MapPut("/customers/{customerId:guid}/stage", async (Guid customerId, ControlPlaneStageRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.ChangeStageAsync(actorId, customerId, request.ExpectedVersion, request.Stage, request.Note, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The customer stage could not be changed"); }
        }).RequireAuthorization();
        adminGroup.MapPut("/customers/{customerId:guid}/assignment", async (Guid customerId, ControlPlaneAssignmentRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.assign", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.AssignAsync(actorId, customerId, request.ExpectedVersion, request.AssignedOperatorId, request.Note, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The customer assignment could not be changed"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/customers/{customerId:guid}/convert", async (Guid customerId, ControlPlaneExpectedVersionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.ConvertAsync(actorId, customerId, request.ExpectedVersion, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status409Conflict, exception.Code, "The customer could not be converted"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/customers/{customerId:guid}/reactivate", async (Guid customerId, ControlPlaneExpectedVersionRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.customer.manage", cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await customers.ReactivateAsync(actorId, customerId, request.ExpectedVersion, cancellationToken)); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status409Conflict, exception.Code, "The customer could not be reactivated"); }
        }).RequireAuthorization();
        adminGroup.MapPost("/customers/{customerId:guid}/offboarding", async (Guid customerId, ControlPlaneCustomerOffboardingRequest request, HttpContext context, IControlPlaneOperatorAuthority authority, IControlPlaneCustomerService customers, IControlPlaneAccessRestrictionService restrictions, ISupportAccessWorkflow supportAccess, ISessionService sessions, IMobileSessionService mobileSessions, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Unauthorized();
            if (!await authority.IsAuthorizedAsync(actorId, "control_plane.access.restrict", cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var profile = await customers.LoadAsync(customerId, cancellationToken);
            if (profile is null) return Results.NotFound();
            // Reject invalid/stale commands before performing irreversible access revocations.
            if (request.TenantId == Guid.Empty || request.ExpectedVersion < 1 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
                return Problem(StatusCodes.Status400BadRequest, "control_plane.offboarding_request_invalid", "Customer offboarding details are invalid");
            if (profile.Customer.Status != "FormerCustomer" && profile.Customer.Version != request.ExpectedVersion)
                return Results.Conflict(new { code = "control_plane.customer_version_conflict" });
            if (profile.Customer.Status is not ("Prospect" or "Customer" or "FormerCustomer"))
                return Problem(StatusCodes.Status409Conflict, "control_plane.customer_not_active", "The customer is not active");
            if (!profile.Subscriptions.Any(item => item.TenantId == request.TenantId) && !profile.Trials.Any(item => item.TenantId == request.TenantId))
                return Problem(StatusCodes.Status409Conflict, "control_plane.customer_tenant_mismatch", "The tenant is not linked to this customer");
            try
            {
                var restriction = await restrictions.LoadAsync(request.TenantId, cancellationToken);
                if (restriction?.Status != "Blocked")
                    restriction = await restrictions.SetAsync(actorId, request.TenantId,
                        new(restriction?.Version ?? 0, true, request.Reason), cancellationToken);
                var revokedWebSessions = await sessions.RevokeTenantAsync(new(request.TenantId), "customer_offboarded", cancellationToken);
                var revokedMobileSessions = await mobileSessions.RevokeTenantAsync(new(request.TenantId), "customer_offboarded", cancellationToken);
                var revokedSupportGrants = await supportAccess.RevokeAllAsync(new(request.TenantId), actorId, "Commercial termination and safe offboarding", cancellationToken);
                var customer = await customers.TerminateAsync(actorId, customerId, request, cancellationToken);
                return Results.Ok(new { customer, accessRestriction = restriction, businessDataRetained = true, revokedWebSessions, revokedMobileSessions, revokedSupportGrants, supportGrantsRevoked = true });
            }
            catch (ControlPlaneAccessRestrictionException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status400BadRequest, exception.Code, "The tenant access restriction could not be changed"); }
            catch (ControlPlaneInquiryException exception) { return exception.Conflict ? Results.Conflict(new { code = exception.Code }) : Problem(StatusCodes.Status409Conflict, exception.Code, "Customer offboarding could not be completed"); }
        }).RequireAuthorization();
        publicGroup.MapPost("/inquiries", async ([FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, PublicControlPlaneInquiryRequest request, IControlPlaneInquiryService inquiries, CancellationToken cancellationToken) =>
        {
            try
            {
                await inquiries.SubmitPublicAsync(idempotencyKey ?? string.Empty, request, cancellationToken);
                return Results.Accepted(value: new { messageKey = "public.inquiry.received" });
            }
            catch (ControlPlaneInquiryException exception) when (exception.Conflict)
            { return Results.Conflict(new { code = exception.Code, messageKey = "public.inquiry.request_conflict" }); }
            catch (ControlPlaneInquiryException exception) when (exception.Code is "public.inquiry.idempotency_key_invalid" or "public.inquiry.request_invalid" or "public.inquiry.email_invalid" or "public.inquiry.phone_invalid")
            { return Problem(StatusCodes.Status400BadRequest, exception.Code, "The request could not be accepted"); }
            catch (ControlPlaneInquiryException exception)
            { return Problem(StatusCodes.Status503ServiceUnavailable, exception.Code, "The request could not be accepted"); }
        }).WithMetadata(new RequestSizeLimitAttribute(16 * 1024));
        group.MapGet("/session/context", async (HttpContext context, IPlatformAdminSurfaceStore surfaceStore, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId)) return Results.Unauthorized();
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identityId)) return Results.Unauthorized();
            var snapshot = await surfaceStore.LoadTenantContextAsync(new(tenantId), cancellationToken);
            if (snapshot is null) return Results.NotFound();
            var session = TryGetSessionScope(context, out var sessionId, out var sessionTenant)
                ? await context.RequestServices.GetRequiredService<ISessionService>().LoadAsync(sessionId, new(identityId), sessionTenant, cancellationToken)
                : null;
            if (session is null) return Results.Unauthorized();
            if (!Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            return Results.Ok(new { authenticated = true, tenantId, identityId, membershipId, context = snapshot, session = new { session.IssuedAt, session.LastActivityAt, inactivityExpiresAt = session.ExpiresAt, session.ReauthenticationExpiresAt, session.MfaVerifiedAt } });
        }).RequireAuthorization();
        group.MapGet("/authorization/check", async (string permission, HttpContext context, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            var subject = await subjectStore.LoadAsync(new(tenantId), membershipId, cancellationToken);
            if (subject is null) return Results.Forbid();
            var scope = Guid.TryParse(context.User.FindFirstValue("branch_id"), out var branchId) && Guid.TryParse(context.User.FindFirstValue("legal_entity_id"), out var entityId)
                ? PermissionScope.ForBranch(new(tenantId), new(entityId), new(branchId))
                : Guid.TryParse(context.User.FindFirstValue("legal_entity_id"), out entityId)
                    ? PermissionScope.ForLegalEntity(new(tenantId), new(entityId))
                    : PermissionScope.ForTenant(new(tenantId));
            return authorizer.Authorize(subject, permission, scope) ? Results.Ok(new { authorized = true }) : Results.Forbid();
        }).RequireAuthorization();
        group.MapGet("/authorization/permissions", async (HttpContext context, IAuthorizationSubjectStore subjectStore, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            var subject = await subjectStore.LoadAsync(new(tenantId), membershipId, cancellationToken);
            if (subject is null) return Results.Forbid();
            var scope = Guid.TryParse(context.User.FindFirstValue("branch_id"), out var branchId) && Guid.TryParse(context.User.FindFirstValue("legal_entity_id"), out var entityId)
                ? PermissionScope.ForBranch(new(tenantId), new(entityId), new(branchId))
                : Guid.TryParse(context.User.FindFirstValue("legal_entity_id"), out entityId)
                    ? PermissionScope.ForLegalEntity(new(tenantId), new(entityId))
                    : PermissionScope.ForTenant(new(tenantId));
            var roleIdsInScope = subject.Assignments
                .Where(a => a.TenantId == subject.TenantId && a.Scope.Contains(scope))
                .Select(a => a.RoleId)
                .ToHashSet();
            var activeRolesInScope = subject.Roles.Where(r => roleIdsInScope.Contains(r.Id) && r.IsActive).ToList();
            var isSuper = activeRolesInScope.Any(r => r.Code is "administrator" or "admin");
            var activeRoleIds = activeRolesInScope.Select(r => r.Id).ToHashSet();
            var perms = subject.Permissions
                .Where(p => p.TenantId == subject.TenantId && activeRoleIds.Contains(p.RoleId) && (isSuper || (p.PermissionCode != "*" && p.PermissionCode != "admin")))
                .Select(p => p.PermissionCode)
                .Distinct()
                .ToList();
            if (isSuper) perms.Add("*");
            return Results.Ok(perms);
        }).RequireAuthorization();
        group.MapGet("/authorization/effective-access", async (HttpContext context, IAuthorizationSubjectStore subjectStore, IPlatformAdminSurfaceStore surfaceStore, IEntitlementSnapshotStore entitlementStore, IEntitlementVerifier entitlementVerifier, IModuleRegistry moduleRegistry, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) || !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            var subject = await subjectStore.LoadAsync(new(tenantId), membershipId, cancellationToken);
            if (subject is null) return Results.Forbid();

            var legalEntityClaim = context.User.FindFirstValue("legal_entity_id");
            var branchClaim = context.User.FindFirstValue("branch_id");
            Guid? legalEntityId = context.Request.Query.TryGetValue("legalEntityId", out var qLid) && Guid.TryParse(qLid, out var parsedLid)
                ? parsedLid
                : Guid.TryParse(legalEntityClaim, out var lid) ? lid : null;
            Guid? branchId = context.Request.Query.TryGetValue("branchId", out var qBid) && Guid.TryParse(qBid, out var parsedBid)
                ? parsedBid
                : Guid.TryParse(branchClaim, out var bid) ? bid : null;

            if ((legalEntityId.HasValue || branchId.HasValue) &&
                !await surfaceStore.OrganizationScopeExistsAsync(new(tenantId), legalEntityId, branchId, cancellationToken))
            {
                return Results.NotFound();
            }

            var scope = branchId.HasValue && legalEntityId.HasValue
                ? PermissionScope.ForBranch(new(tenantId), new(legalEntityId.Value), new(branchId.Value))
                : legalEntityId.HasValue
                    ? PermissionScope.ForLegalEntity(new(tenantId), new(legalEntityId.Value))
                    : PermissionScope.ForTenant(new(tenantId));

            var roleIdsInScope = subject.Assignments
                .Where(a => a.TenantId == subject.TenantId && a.Scope.Contains(scope))
                .Select(a => a.RoleId)
                .ToHashSet();

            var activeRolesInScope = subject.Roles
                .Where(r => roleIdsInScope.Contains(r.Id) && r.IsActive)
                .ToList();

            var isSuper = activeRolesInScope.Any(r => r.Code is "administrator" or "admin");

            HashSet<string> effectivePermissions = [];
            var activeRoleIds = activeRolesInScope.Select(r => r.Id).ToHashSet();
            if (isSuper)
            {
                effectivePermissions.Add("*");
                foreach (var p in subject.Permissions.Where(p => activeRoleIds.Contains(p.RoleId) && p.TenantId == subject.TenantId))
                {
                    effectivePermissions.Add(p.PermissionCode);
                }
            }
            else
            {
                foreach (var p in subject.Permissions.Where(p => activeRoleIds.Contains(p.RoleId) && p.TenantId == subject.TenantId && p.PermissionCode is not "*" and not "admin"))
                {
                    effectivePermissions.Add(p.PermissionCode);
                }
            }

            var entitlement = await entitlementStore.LoadLatestAsync(new(tenantId), cancellationToken);
            var isEntitlementValid = entitlement is not null && entitlementVerifier.Verify(entitlement);

            var entitledModulesSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "home", "settings", "preview", "domain-settings", "users", "iam", "identity"
            };

            var allManifests = moduleRegistry?.GetAll() ?? [];
            foreach (var manifest in allManifests)
            {
                if (!manifest.Purchasable)
                {
                    entitledModulesSet.Add(manifest.Id);
                }
                else if (isEntitlementValid && entitlement!.Modules.Contains(manifest.Id, StringComparer.OrdinalIgnoreCase))
                {
                    entitledModulesSet.Add(manifest.Id);
                }
            }

            var moduleInstances = await surfaceStore.ListModuleInstancesForAccessAsync(new(tenantId), legalEntityId, cancellationToken);
            var moduleStatuses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var manifest in allManifests)
            {
                var matchingInstances = moduleInstances
                    .Where(m => string.Equals(m.ModuleId, manifest.Id, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var entityInstances = legalEntityId.HasValue
                    ? matchingInstances.Where(m => string.Equals(m.ScopeType, "legal_entity", StringComparison.OrdinalIgnoreCase) && m.ScopeId == legalEntityId.Value).ToList()
                    : [];
                var tenantInstances = matchingInstances
                    .Where(m => string.Equals(m.ScopeType, "tenant", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // A conflicting identity is an authorization failure, not a
                // reason to select the first row returned by the database.
                var ambiguous = entityInstances.Count > 1 ||
                    (!legalEntityId.HasValue && tenantInstances.Count > 1) ||
                    (legalEntityId.HasValue && entityInstances.Count == 0 && tenantInstances.Count > 1);
                var scopedInstance = ambiguous
                    ? null
                    : legalEntityId.HasValue
                        ? entityInstances.FirstOrDefault() ?? tenantInstances.FirstOrDefault()
                        : tenantInstances.FirstOrDefault();

                if (ambiguous)
                {
                    moduleStatuses[manifest.Id] = "Disabled";
                }
                else if (scopedInstance is not null)
                {
                    moduleStatuses[manifest.Id] = scopedInstance.Status;
                }
                else
                {
                    if (!manifest.Purchasable)
                    {
                        moduleStatuses[manifest.Id] = "Active";
                    }
                    else
                    {
                        // Purchasable modules require explicit operational activation; absent instance is Disabled
                        moduleStatuses[manifest.Id] = "Disabled";
                    }
                }
            }

            var version = $"{tenantId:N}:{membershipId:N}:{legalEntityId?.ToString("N") ?? "none"}:{branchId?.ToString("N") ?? "none"}:{subject.Version}";

            return Results.Ok(new
            {
                tenantId,
                membershipId,
                legalEntityId,
                branchId,
                isSuper,
                permissions = effectivePermissions.ToList(),
                entitledModules = entitledModulesSet.ToList(),
                moduleStatuses,
                version
            });
        }).RequireAuthorization();
        group.MapPost("/context/organization", async (OrganizationSelection request, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId)) return Results.Unauthorized();
            if (request.LegalEntityId is not null && !Guid.TryParse(request.LegalEntityId, out _)) return Problem(StatusCodes.Status400BadRequest, "organization.legal_entity_invalid", "Legal entity identifier is invalid");
            if (request.BranchId is not null && !Guid.TryParse(request.BranchId, out _)) return Problem(StatusCodes.Status400BadRequest, "organization.branch_invalid", "Branch identifier is invalid");
            var legalEntityId = request.LegalEntityId is null ? (Guid?)null : Guid.Parse(request.LegalEntityId);
            var branchId = request.BranchId is null ? (Guid?)null : Guid.Parse(request.BranchId);
            if (!await surfaceStore.OrganizationScopeExistsAsync(new(tenantId), legalEntityId, branchId, cancellationToken)) return Results.NotFound();
            var claims = context.User.Claims.Where(claim => claim.Type is not "legal_entity_id" and not "branch_id").ToList();
            if (legalEntityId is not null) claims.Add(new Claim("legal_entity_id", legalEntityId.Value.ToString("D")));
            if (branchId is not null) claims.Add(new Claim("branch_id", branchId.Value.ToString("D")));
            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapPost("/tenants/{tenantId:guid}/users", async (Guid tenantId, CreateUserRequest request, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!await HasTenantPermissionAsync(context, tenant, "platform.identity.manage", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            try
            {
                var result = await users.CreateAsync(tenant, request.Name, request.EmailPrefix, request.RoleIds ?? [], cancellationToken);
                return Results.Created($"/api/v1/tenants/{tenantId:D}/users/{result.User.Id:D}", result);
            }
            catch (ArgumentException exception) when (exception.Message is "identity.email_prefix_invalid" or "identity.name_invalid") { return Problem(StatusCodes.Status400BadRequest, exception.Message, "User data is invalid"); }
            catch (InvalidOperationException exception) when (exception.Message is "identity.email_prefix_already_used" or "identity.role_assignment_invalid" or "identity.user_limit_reached" or "identity.entitlement_unavailable" or "tenant.unavailable") { return Problem(StatusCodes.Status409Conflict, exception.Message, "User could not be created"); }
        }).Produces(StatusCodes.Status201Created).Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status409Conflict).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/users", async (Guid tenantId, string? search, bool? active, int? offset, int? limit, int? page, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!await HasTenantPermissionAsync(context, tenant, "platform.identity.read", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            var pageSize = Math.Clamp(limit ?? 20, 1, 100); var pageNumber = Math.Max(1, page ?? ((offset ?? 0) / pageSize) + 1);
            try { return Results.Ok(await users.ListAsync(tenant, search, active, (pageNumber - 1) * pageSize, pageSize, cancellationToken)); }
            catch (ArgumentOutOfRangeException exception) { return Problem(StatusCodes.Status400BadRequest, "identity.pagination_invalid", exception.Message); }
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/users/{identityId:guid}", async (Guid tenantId, Guid identityId, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!await HasTenantPermissionAsync(context, tenant, "platform.identity.read", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            return await users.FindAsync(tenant, new(identityId), cancellationToken) is { } user ? Results.Ok(user) : Results.NotFound();
        }).RequireAuthorization();
        group.MapPost("/tenants/{tenantId:guid}/users/{identityId:guid}/password-reset", async (Guid tenantId, Guid identityId, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || !await HasTenantPermissionAsync(context, tenant, "platform.identity.manage", subjectStore, authorizer, cancellationToken) || !await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken)) return Results.Forbid();
            return await users.ResetPasswordAsync(tenant, new(identityId), cancellationToken) is { } password ? Results.Ok(new { temporaryPassword = password }) : Results.NotFound();
        }).RequireAuthorization();
        group.MapPost("/tenants/{tenantId:guid}/users/{identityId:guid}/deactivate", (Guid tenantId, Guid identityId, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) => SetUserActiveAsync(false, tenantId, identityId, context, users, subjectStore, authorizer, cancellationToken)).RequireAuthorization();
        group.MapPost("/tenants/{tenantId:guid}/users/{identityId:guid}/reactivate", (Guid tenantId, Guid identityId, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) => SetUserActiveAsync(true, tenantId, identityId, context, users, subjectStore, authorizer, cancellationToken)).Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces(StatusCodes.Status409Conflict).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/login-domain", async (Guid tenantId, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!await HasTenantPermissionAsync(context, tenant, "platform.tenancy.read", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            return await users.LoadLoginDomainAsync(tenant, cancellationToken) is { } domain ? Results.Ok(new { loginDomain = domain }) : Results.NotFound();
        }).RequireAuthorization();
        group.MapPut("/tenants/{tenantId:guid}/login-domain", async (Guid tenantId, LoginDomainRequest request, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || !await HasTenantPermissionAsync(context, tenant, "platform.tenancy.manage", subjectStore, authorizer, cancellationToken) || !await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(new { loginDomain = await users.ChangeLoginDomainAsync(tenant, request.LoginDomain, cancellationToken) }); }
            catch (ArgumentException exception) { return Problem(StatusCodes.Status400BadRequest, "tenant.login_domain_invalid", exception.Message); }
            catch (InvalidOperationException exception) when (exception.Message is "tenant.login_domain_already_used" or "tenant.not_found") { return Problem(StatusCodes.Status409Conflict, exception.Message, "Login domain could not be changed"); }
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/organization", async (Guid tenantId, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.organization.read", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            return await surfaceStore.LoadTenantContextAsync(new(tenantId), cancellationToken) is { } snapshot ? Results.Ok(snapshot) : Results.NotFound();
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/roles", async (Guid tenantId, int? offset, int? limit, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.role.manage", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await surfaceStore.ListRolesAsync(new(tenantId), offset ?? 0, limit ?? 100, cancellationToken)); }
            catch (ArgumentOutOfRangeException exception) { return Problem(StatusCodes.Status400BadRequest, "platform.pagination_invalid", exception.Message); }
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/permission-catalog", async (Guid tenantId, HttpContext context, IEnumerable<IModuleManifestProvider> modules, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.role.manage", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            return Results.Ok(modules.SelectMany(module => module.Manifest.Permissions.Select(permission => new { module = module.Manifest.Id, code = permission }))
                .DistinctBy(permission => permission.code, StringComparer.Ordinal).OrderBy(permission => permission.module, StringComparer.Ordinal).ThenBy(permission => permission.code, StringComparer.Ordinal).ToArray());
        }).RequireAuthorization();
        group.MapPut("/tenants/{tenantId:guid}/roles/{roleId:guid}/permissions", async (Guid tenantId, Guid roleId, RolePermissionsRequest request, HttpContext context, IRolePermissionAdministration roles, IEnumerable<IModuleManifestProvider> modules, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
                !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) ||
                !await HasTenantPermissionAsync(context, tenant, "platform.role.manage", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken))
                return Problem(StatusCodes.Status403Forbidden, "auth.mfa_step_up_required", "Recent multi-factor verification is required");
            var catalog = modules.SelectMany(module => module.Manifest.Permissions).ToHashSet(StringComparer.Ordinal);
            var subject = await subjectStore.LoadAsync(tenant, membershipId, cancellationToken);
            if (subject is null) return Results.Forbid();
            var grantablePermissions = catalog.Where(permission => authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant))).ToHashSet(StringComparer.Ordinal);
            try
            {
                return Results.Ok(await roles.ReplacePermissionsAsync(tenant, roleId, request.ExpectedVersion, request.PermissionCodes ?? [], catalog, grantablePermissions, actorId, membershipId, cancellationToken));
            }
            catch (RolePermissionMutationException exception) when (exception.Code is "platform.role_permissions_invalid" or "platform.permission_unknown")
            { return Problem(StatusCodes.Status400BadRequest, exception.Code, "The role permissions are invalid"); }
            catch (RolePermissionMutationException exception) when (exception.Code == "platform.permission_grant_forbidden")
            { return Results.Forbid(); }
            catch (RolePermissionMutationException exception) when (exception.Code == "platform.role_not_found")
            { return Results.NotFound(); }
            catch (RolePermissionMutationException exception)
            { return Problem(StatusCodes.Status409Conflict, exception.Code, "The role permissions could not be changed"); }
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/modules", async (Guid tenantId, int? offset, int? limit, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.module.view", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await surfaceStore.ListModuleInstancesAsync(new(tenantId), offset ?? 0, limit ?? 100, cancellationToken)); }
            catch (ArgumentOutOfRangeException exception) { return Problem(StatusCodes.Status400BadRequest, "platform.pagination_invalid", exception.Message); }
        }).RequireAuthorization();
        group.MapPost("/tenants/{tenantId:guid}/modules", async (Guid tenantId, ModuleInstanceRequest request, HttpContext context, NpgsqlModuleLifecycleCommandService commands, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            var tenant = new TenantId(tenantId);
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            if (!await HasTenantPermissionAsync(context, tenant, "platform.module.activate", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_required", "Recent multi-factor verification is required");
            var idempotencyKey = context.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(idempotencyKey)) return Problem(StatusCodes.Status400BadRequest, "module.instance_idempotency_key_required", "An idempotency key is required");
            try { return Results.Created($"/api/v1/tenants/{tenantId:D}/modules", await commands.RequestInstanceAsync(tenant, actorId, membershipId, idempotencyKey, request, cancellationToken)); }
            catch (KeyNotFoundException exception) { return Results.NotFound(new { code = exception.Message }); }
            catch (ArgumentException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Message, "Module instance request is invalid"); }
            catch (InvalidOperationException exception) when (exception.Message is "module.not_entitled" or "module.not_purchasable" || exception.Message.StartsWith("module.dependency_not_entitled:", StringComparison.Ordinal))
            { return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: exception.Message.Split(':')[0], extensions: new Dictionary<string, object?> { ["code"] = exception.Message }); }
            catch (InvalidOperationException exception) { return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: exception.Message, extensions: new Dictionary<string, object?> { ["code"] = exception.Message }); }
        }).RequireAuthorization().Produces<ModuleLifecycleCommandResult>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost("/tenants/{tenantId:guid}/modules/{moduleInstanceId:guid}/activate", async (Guid tenantId, Guid moduleInstanceId, JsonElement requestPayload, HttpContext context, NpgsqlModuleLifecycleCommandService commands, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
            await RunModuleLifecycleCommandAsync(tenantId, moduleInstanceId, requestPayload, context, commands, subjectStore, authorizer, mfa, policy, goLive: false, cancellationToken)).RequireAuthorization();
        group.MapPost("/tenants/{tenantId:guid}/modules/{moduleInstanceId:guid}/go-live", async (Guid tenantId, Guid moduleInstanceId, JsonElement requestPayload, HttpContext context, NpgsqlModuleLifecycleCommandService commands, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
            await RunModuleLifecycleCommandAsync(tenantId, moduleInstanceId, requestPayload, context, commands, subjectStore, authorizer, mfa, policy, goLive: true, cancellationToken)).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/settings", async (Guid tenantId, int? offset, int? limit, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.settings.read", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await surfaceStore.ListSettingsAsync(new(tenantId), offset ?? 0, limit ?? 100, cancellationToken)); }
            catch (ArgumentOutOfRangeException exception) { return Problem(StatusCodes.Status400BadRequest, "platform.pagination_invalid", exception.Message); }
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/audit", async (Guid tenantId, int? offset, int? limit, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.audit.view", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            try { return Results.Ok(await surfaceStore.ListAuditAsync(new(tenantId), offset ?? 0, limit ?? 100, cancellationToken)); }
            catch (ArgumentOutOfRangeException exception) { return Problem(StatusCodes.Status400BadRequest, "platform.pagination_invalid", exception.Message); }
        }).RequireAuthorization();
        group.MapGet("/tenants/{tenantId:guid}/entitlement", async (Guid tenantId, HttpContext context, IPlatformAdminSurfaceStore surfaceStore, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken) =>
        {
            if (!await HasTenantPermissionAsync(context, new(tenantId), "platform.module.view", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
            return await surfaceStore.LoadEntitlementAsync(new(tenantId), cancellationToken) is { } entitlement ? Results.Ok(entitlement) : Results.NotFound();
        }).RequireAuthorization();
        group.MapPost("/messaging/replay", async (MessageReplayRequest request, HttpContext context, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, IMessageReplayService replay, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(request.MessageId, out var messageId) || !Guid.TryParse(request.TenantId, out var tenantId)) return Problem(StatusCodes.Status400BadRequest, "message.replay_context_invalid", "Replay context is invalid");
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId) || !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
            if (!string.Equals(context.User.FindFirstValue("tenant_id"), tenantId.ToString("D"), StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
            if (!await HasFreshMfaAsync(context, new(operatorId), mfa, policy, cancellationToken)) return Problem(StatusCodes.Status403Forbidden, "auth.mfa_required", "Recent multi-factor verification is required");
            var subject = await subjectStore.LoadAsync(new(tenantId), membershipId, cancellationToken);
            if (subject is null || !authorizer.Authorize(subject, "platform.messaging.replay", PermissionScope.ForTenant(new(tenantId)))) return Results.Forbid();
            try
            {
                await replay.ReplayAsync(messageId, new(tenantId), request.ConsumerEndpoint, operatorId, request.Reason, cancellationToken);
                return Results.NoContent();
            }
            catch (KeyNotFoundException) { return Problem(StatusCodes.Status404NotFound, "message.replay_not_found", "Message replay target was not found"); }
            catch (InvalidOperationException exception) when (exception.Message == "message.replay_not_authorized") { return Problem(StatusCodes.Status409Conflict, exception.Message, "Message replay requires an unresolved error record"); }
            catch (InvalidOperationException exception) when (exception.Message == "message.replay_unavailable") { return Problem(StatusCodes.Status503ServiceUnavailable, exception.Message, "Message replay is unavailable while messaging is not configured"); }
        }).RequireAuthorization();
        if (app.Configuration.GetValue<bool>("TODIR_STAGING_VERIFICATION") && !string.IsNullOrWhiteSpace(app.Configuration["TODIR_STAGING_REPLAY_TOKEN"]))
        {
            group.MapPost("/internal/messages/{messageId:guid}/replay", async (Guid messageId, StagingReplayRequest request, HttpContext context, IMessageReplayService replay, IConfiguration configuration, CancellationToken cancellationToken) =>
            {
                var expected = configuration["TODIR_STAGING_REPLAY_TOKEN"];
                var supplied = context.Request.Headers["X-Staging-Replay-Token"].ToString();
                if (string.IsNullOrWhiteSpace(expected) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(supplied))) return Results.Unauthorized();
                if (!Guid.TryParse(request.TenantId, out var tenantId) || !Guid.TryParse(request.OperatorId, out var operatorId)) return Problem(StatusCodes.Status400BadRequest, "message.replay_context_invalid", "Replay context is invalid");
                try
                {
                    await replay.ReplayAsync(messageId, new(tenantId), OutboxPublishedMessageConsumer.EndpointName, operatorId, request.Reason, cancellationToken);
                    return Results.NoContent();
                }
                catch (KeyNotFoundException) { return Problem(StatusCodes.Status404NotFound, "message.replay_not_found", "Message replay target was not found"); }
                catch (InvalidOperationException exception) when (exception.Message == "message.replay_not_authorized") { return Problem(StatusCodes.Status409Conflict, exception.Message, "Message replay requires an unresolved error record"); }
                catch (InvalidOperationException exception) when (exception.Message == "message.replay_unavailable") { return Problem(StatusCodes.Status503ServiceUnavailable, exception.Message, "Message replay is unavailable while messaging is not configured"); }
            }).RequireRateLimiting("auth");
        }
        return app;
    }

    private sealed record OrganizationSelection(string? LegalEntityId, string? BranchId);
    private sealed record LoginRequest(string Email, string Password);
    private sealed record MfaVerificationRequest(string ChallengeToken, string Code);
    private sealed record MfaStepUpRequest(string Code);
    private sealed record MfaEnrollmentConfirmationRequest(string EnrollmentToken, string Code);
    private sealed record InitialPasswordChangeRequest(string ChallengeToken, string NewPassword);
    private sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
    private sealed record CreateUserRequest(string Name, string EmailPrefix, Guid[]? RoleIds);
    private sealed record RolePermissionsRequest(long ExpectedVersion, string[]? PermissionCodes);
    private sealed record ControlPlaneOperatorPermissionsRequest(long ExpectedVersion, string[]? PermissionCodes, string Status, string Reason);
    private sealed record CreateControlPlaneOperatorRequest(string Name, string EmailPrefix, string[]? PermissionCodes, string Reason);
    private sealed record ControlPlaneActivityRequest(long ExpectedVersion, string ActivityType, string? Note, DateTimeOffset? FollowUpAt);
    private sealed record ControlPlaneStageRequest(long ExpectedVersion, string Stage, string? Note);
    private sealed record ControlPlaneAssignmentRequest(long ExpectedVersion, Guid? AssignedOperatorId, string? Note);
    private sealed record ControlPlaneExpectedVersionRequest(long ExpectedVersion);
    private sealed record CollectionScheduleRequest(IReadOnlyList<CollectionInstallmentRequest> Installments);
    private sealed record ControlPlaneReceiptReversalRequest(long ExpectedVersion, string Reason);
    private sealed record LoginDomainRequest(string LoginDomain);
    private sealed record MessageReplayRequest(string MessageId, string TenantId, string ConsumerEndpoint, string Reason);
    private sealed record StagingReplayRequest(string TenantId, string OperatorId, string Reason);

    private static IResult Problem(int statusCode, string code, string title) => Results.Problem(statusCode: statusCode, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static async Task<bool> HasFreshMfaAsync(HttpContext context, IdentityId identityId, MfaCredentialManager mfa, SessionPolicy policy, CancellationToken cancellationToken)
    {
        if (!await mfa.IsEnabledAsync(identityId, cancellationToken)) return false;
        if (!TryGetCurrentSessionScope(context, out var sessionId, out var tenantId, out var mobile)) return false;
        var mfaVerifiedAt = mobile ? (await context.RequestServices.GetRequiredService<IMobileSessionService>().LoadAsync(sessionId, identityId, tenantId, cancellationToken))?.MfaVerifiedAt : (await context.RequestServices.GetRequiredService<ISessionService>().LoadAsync(sessionId, identityId, tenantId, cancellationToken))?.MfaVerifiedAt;
        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        return mfaVerifiedAt is { } verifiedAt && verifiedAt <= now && now - verifiedAt <= policy.MfaFreshness;
    }

    private static X509Certificate2 LoadOAuthCertificate(IConfiguration configuration, string certificateKey, string passwordKey)
    {
        var encoded = configuration[certificateKey];
        var password = configuration[passwordKey];
        if (string.IsNullOrWhiteSpace(encoded) || string.IsNullOrWhiteSpace(password)) throw new InvalidOperationException("identity.oauth_signing_credentials_required");
        try
        {
            var certificate = X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(encoded), password, X509KeyStorageFlags.EphemeralKeySet);
            if (!certificate.HasPrivateKey) throw new InvalidOperationException($"{certificateKey} must contain a private key.");
            return certificate;
        }
        catch (FormatException exception) { throw new InvalidOperationException($"{certificateKey} is invalid.", exception); }
        catch (CryptographicException exception) { throw new InvalidOperationException($"{certificateKey} could not be loaded.", exception); }
    }

    private static bool TryGetSafeWebLoginUri(string? configuredUri, HttpContext context, out string uri)
    {
        uri = string.Empty;
        if (string.IsNullOrWhiteSpace(configuredUri) || !Uri.TryCreate(configuredUri, UriKind.Absolute, out var parsed) || parsed.UserInfo.Length > 0 || parsed.Fragment.Length > 0 || parsed.Query.Length > 0 || parsed.Scheme is not ("https" or "http")) return false;
        if (!context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment() && !string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
        uri = parsed.ToString();
        return true;
    }

    private static bool TryGetUserScope(HttpContext context, out TenantId tenantId, out IdentityId identityId)
    {
        if (Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenant) && Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var identity))
        {
            tenantId = new TenantId(tenant);
            identityId = new IdentityId(identity);
            return true;
        }

        tenantId = default;
        identityId = default;
        return false;
    }

    private static bool TryGetSessionScope(HttpContext context, out Guid sessionId, out TenantId tenantId)
    {
        if (Guid.TryParse(context.User.FindFirstValue("session_id"), out sessionId) && Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenant))
        {
            tenantId = new TenantId(tenant);
            return true;
        }
        sessionId = Guid.Empty;
        tenantId = default;
        return false;
    }

    private static bool TryGetCurrentSessionScope(HttpContext context, out Guid sessionId, out TenantId tenantId, out bool mobile)
    {
        if (Guid.TryParse(context.User.FindFirstValue("mobile_session_id"), out sessionId) && Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var mobileTenant)) { tenantId = new TenantId(mobileTenant); mobile = true; return true; }
        mobile = false; return TryGetSessionScope(context, out sessionId, out tenantId);
    }

    private static async Task<IResult> RenderAuthenticationResult(AuthenticationFlowResult result, HttpContext context)
    {
        if (result.State == AuthenticationNextStep.Rejected) return Problem(StatusCodes.Status401Unauthorized, result.ErrorCode ?? "auth.invalid_credentials", "Authentication could not be completed");
        if (result.State == AuthenticationNextStep.Authenticated && result.Session is { } session)
        {
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, session.IdentityId.Value.ToString("D")),
                new Claim("membership_id", session.MembershipId.Value.ToString("D")),
                new Claim("tenant_id", session.TenantId.Value.ToString("D")),
                new Claim("security_stamp", session.SecurityStamp.ToString("D")),
                new Claim("session_id", session.SessionId.ToString("D")),
                new Claim("mfa_verified", result.MfaVerified.ToString().ToLowerInvariant()),
                new Claim("reauthentication_expires_at", (session.ReauthenticationExpiresAt ?? session.ExpiresAt).ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            };
            if (session.LegalEntityId is { } legalEntity) claims = [.. claims, new Claim("legal_entity_id", legalEntity.Value.ToString("D"))];
            if (session.BranchId is { } branch) claims = [.. claims, new Claim("branch_id", branch.Value.ToString("D"))];
            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
            return Results.Ok(new { state = result.State.ToString(), authenticated = true, tenantId = session.TenantId.Value, session = new { session.ExpiresAt, session.ReauthenticationExpiresAt, session.MfaVerifiedAt } });
        }
        return Results.Ok(new
        {
            state = result.State.ToString(),
            challengeToken = result.ChallengeToken,
            errorCode = result.ErrorCode
        });
    }

    private static async Task<IResult> SetUserActiveAsync(bool active, Guid tenantId, Guid identityId, HttpContext context, IUserAccountAdminStore users, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        if (!await HasTenantPermissionAsync(context, tenant, "platform.identity.manage", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
        try { return await users.SetActiveAsync(tenant, new(identityId), active, cancellationToken) ? Results.NoContent() : Results.NotFound(); }
        catch (InvalidOperationException exception) when (exception.Message is "identity.user_limit_reached" or "identity.entitlement_unavailable" or "control_plane.last_operator_admin_protected") { return Problem(StatusCodes.Status409Conflict, exception.Message, "Identity status could not be changed"); }
    }

    private static async Task<bool> HasTenantPermissionAsync(HttpContext context, TenantId tenant, string permission, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId) || !string.Equals(context.User.FindFirstValue("tenant_id"), tenant.Value.ToString("D"), StringComparison.OrdinalIgnoreCase)) return false;
        var subject = await subjectStore.LoadAsync(tenant, membershipId, cancellationToken);
        return subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForTenant(tenant));
    }

    private static async Task<bool> HasLegalEntityPermissionAsync(HttpContext context, Guid legalEntityId, string permission,
        IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
            !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return false;
        var tenant = new TenantId(tenantId);
        var subject = await subjectStore.LoadAsync(tenant, membershipId, cancellationToken);
        return subject is not null && authorizer.Authorize(subject, permission,
            PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId)));
    }

    private static async Task<bool> HasAnyLegalEntityPermissionAsync(HttpContext context, Guid legalEntityId, IReadOnlyCollection<string> permissions,
        IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(context.User.FindFirstValue("tenant_id"), out var tenantId) ||
            !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return false;
        var tenant = new TenantId(tenantId);
        var subject = await subjectStore.LoadAsync(tenant, membershipId, cancellationToken);
        return subject is not null && permissions.Any(permission => authorizer.Authorize(subject, permission,
            PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId))));
    }

    private static async Task<(bool Email, bool WhatsApp)> GetNotificationChannelAvailabilityAsync(TenantId tenantId, Guid legalEntityId,
        ICommunicationGateway communication, ICommunicationCredentialResolver credentials, CancellationToken cancellationToken)
    {
        var definitions = communication.GetProviderDefinitions().Where(provider => provider.Available).Select(provider => provider.Provider).ToHashSet();
        var accounts = await communication.ListAccountsAsync(tenantId, cancellationToken);
        var eligible = accounts.Where(account => account.Enabled && account.LegalEntityId == legalEntityId && definitions.Contains(account.Provider));
        var emailAvailable = false;
        var whatsAppAvailable = false;
        foreach (var account in eligible)
        {
            var configured = credentials.Resolve(account.CredentialReference, account.Provider);
            var credentialReady = account.Provider switch
            {
                CommunicationProvider.MetaWhatsApp => !string.IsNullOrWhiteSpace(configured?.AccessToken),
                CommunicationProvider.TwilioWhatsApp => !string.IsNullOrWhiteSpace(configured?.AccountSid) && !string.IsNullOrWhiteSpace(configured.AuthToken),
                CommunicationProvider.Email => !string.IsNullOrWhiteSpace(configured?.AccessToken),
                _ => false
            };
            if (!credentialReady) continue;
            if (account.Channel == CommunicationChannel.Email) emailAvailable = true;
            if (account.Channel == CommunicationChannel.WhatsApp) whatsAppAvailable = true;
        }
        return (emailAvailable, whatsAppAvailable);
    }

    private static async Task<IResult> RunModuleLifecycleCommandAsync(Guid tenantId, Guid moduleInstanceId, JsonElement requestPayload, HttpContext context, NpgsqlModuleLifecycleCommandService commands, IAuthorizationSubjectStore subjectStore, IPermissionAuthorizer authorizer, MfaCredentialManager mfa, SessionPolicy policy, bool goLive, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
            !Guid.TryParse(context.User.FindFirstValue("membership_id"), out var membershipId)) return Results.Unauthorized();
        if (!await HasTenantPermissionAsync(context, tenant, "platform.module.activate", subjectStore, authorizer, cancellationToken)) return Results.Forbid();
        if (!await HasFreshMfaAsync(context, new(actorId), mfa, policy, cancellationToken))
            return Problem(StatusCodes.Status403Forbidden, "auth.mfa_required", "Recent multi-factor verification is required");
        var idempotencyKey = context.Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(idempotencyKey)) return Problem(StatusCodes.Status400BadRequest, "module.operation_idempotency_key_required", "An idempotency key is required");
        try
        {
            var result = goLive
                ? await commands.GoLiveAsync(tenant, moduleInstanceId, actorId, membershipId, idempotencyKey, requestPayload, cancellationToken)
                : await commands.ActivateAsync(tenant, moduleInstanceId, actorId, membershipId, idempotencyKey, requestPayload, cancellationToken);
            return Results.Ok(result);
        }
        catch (KeyNotFoundException) { return Results.NotFound(); }
        catch (ArgumentException exception) { return Problem(StatusCodes.Status400BadRequest, exception.Message, "Module operation could not be started"); }
        catch (InvalidOperationException exception) when (exception.Message is "module.not_entitled" or "module.go_live_not_entitled" or "module.entitlement_changed_during_activation")
        { return Problem(StatusCodes.Status403Forbidden, exception.Message, "The current entitlement does not allow this operation"); }
        catch (InvalidOperationException exception) { return Problem(StatusCodes.Status409Conflict, exception.Message.Split(':')[0], "Module operation could not be completed"); }
    }

    private static async Task<object> OwnerReadinessAsync(string owner, bool required, Guid legalEntityId,
        Func<CancellationToken, Task<(bool Ready, int Count, IReadOnlyList<string> Missing)>> evaluate, CancellationToken cancellationToken)
    {
        if (!required) return new { owner, legalEntityId, applicability = "Optional", status = "Optional", configuredRecordCount = 0, missing = Array.Empty<string>() };
        try
        {
            var value = await evaluate(cancellationToken);
            return new { owner, legalEntityId, applicability = "Required", status = value.Ready ? "RequiredComplete" : "RequiredIncomplete", configuredRecordCount = value.Count, missing = value.Missing };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            return new { owner, legalEntityId, applicability = "Required", status = "Unavailable", configuredRecordCount = 0, missing = Array.Empty<string>() };
        }
    }

}
