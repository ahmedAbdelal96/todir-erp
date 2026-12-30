using System.Security.Claims;
using Core.Authorization;
using Core.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modules.RealEstateDevelopment.DTOs;
using Shared.Primitives.Identifiers;

namespace Modules.RealEstateDevelopment.Services;

public static partial class RealEstateDevelopmentEndpoints
{
    public static IEndpointRouteBuilder MapRealEstateDevelopmentOperations(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/real-estate-development/legal-entities/{legalEntityId:guid}")
            .WithTags("Real Estate Development")
            .RequireAuthorization()
            .RequireRateLimiting("api")
            .AddModuleLifecycleEnforcement();

        MapCollections(group);
        MapHandover(group);
        MapPortfolio(group);
        MapCommissions(group);
        MapDevelopmentCosts(group);
        group.MapGet("/developments", async (Guid legalEntityId, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            return Results.Ok(await service.ListDevelopmentsAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, ct));
        }).RequireModuleRead("real-estate-development", "realestate.development.read");

        group.MapPost("/developments", async (Guid legalEntityId, CreateRealEstateDevelopmentRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.CreateDevelopmentAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/developments/{result.Id:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.development.manage");

        group.MapGet("/developments/{developmentId:guid}", async (Guid legalEntityId, Guid developmentId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.development.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetDevelopmentAsync(access.Tenant, legalEntityId, developmentId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.development.read");

        group.MapGet("/properties/availability", async (Guid legalEntityId, Guid? developmentId, Guid? projectId, string? unitType,
            string? releaseState, string? availabilityStatus, Guid? locationId, decimal? minArea, decimal? maxArea,
            string? sortBy, string? sortDir, string? search, int? page, int? pageSize, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try
            {
                return Results.Ok(await service.SearchPropertiesAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    new(developmentId, projectId, unitType, releaseState, search, page ?? 1, pageSize ?? 50,
                        availabilityStatus, locationId, minArea, maxArea, sortBy, sortDir), ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.property.read");

        group.MapGet("/properties/{unitId:guid}", async (Guid legalEntityId, Guid unitId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetPropertyDetailAsync(access.Tenant, legalEntityId, unitId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.property.read");

        group.MapGet("/developments/{developmentId:guid}/properties/{unitId:guid}/revisions", async (Guid legalEntityId,
            Guid developmentId, Guid unitId, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListPropertyRevisionsAsync(access.Tenant, legalEntityId, developmentId, unitId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.property.read");

        group.MapPost("/developments/{developmentId:guid}/properties/{unitId:guid}/revisions", async (Guid legalEntityId,
            Guid developmentId, Guid unitId, RevisePropertySpecificationRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                return Results.Ok(await service.RevisePropertySpecificationAsync(access.Tenant, legalEntityId, developmentId, unitId,
                    access.ActorId, access.MembershipId, Correlation(http), key, request, ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.property.manage");

        group.MapGet("/developments/{developmentId:guid}/properties/{unitId:guid}/rights", async (Guid legalEntityId,
            Guid developmentId, Guid unitId, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListPropertyRightsAsync(access.Tenant, legalEntityId, developmentId, unitId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.property.read");

        group.MapPost("/developments/{developmentId:guid}/properties", async (Guid legalEntityId, Guid developmentId,
            CreatePropertyUnitRequest request, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.CreatePropertyUnitAsync(access.Tenant, legalEntityId, developmentId, access.ActorId,
                    access.MembershipId, Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/properties/{result.Id:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.property.manage");

        group.MapGet("/developments/{developmentId:guid}/locations", async (Guid legalEntityId, Guid developmentId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListPropertyLocationsAsync(access.Tenant, legalEntityId, developmentId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.property.read");

        group.MapPost("/developments/{developmentId:guid}/locations", async (Guid legalEntityId, Guid developmentId, CreatePropertyLocationRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            if (request.DevelopmentId != developmentId) return Results.BadRequest(new { code = "realestate.development_scope_invalid" });
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.CreatePropertyLocationAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/developments/{developmentId:D}/locations/{result.Id:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.property.manage");

        group.MapPost("/developments/{developmentId:guid}/properties/{unitId:guid}/verify-authority", async (Guid legalEntityId,
            Guid developmentId, Guid unitId, VerifyPropertyAuthorityRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.authority.verify", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try
            {
                return Results.Ok(await service.RecordAuthorityAsync(access.Tenant, legalEntityId, developmentId, unitId,
                    access.ActorId, access.MembershipId, Correlation(http), request, ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.authority.verify");

        group.MapPost("/developments/{developmentId:guid}/properties/{unitId:guid}/release", async (Guid legalEntityId,
            Guid developmentId, Guid unitId, ChangePropertyReleaseRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.release", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                return Results.Ok(await service.ChangeReleaseAsync(access.Tenant, legalEntityId, developmentId, unitId,
                    access.ActorId, access.MembershipId, Correlation(http), key, request, ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.property.release");

        group.MapPost("/property-rights", async (Guid legalEntityId, CreatePropertyRightRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.property.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            if (request.IndependenceVerified && !await HasPermissionAsync(access, subjects, authorizer, "realestate.authority.verify", legalEntityId, ct)) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.AddPropertyRightAsync(access.Tenant, legalEntityId, request.DevelopmentId, access.ActorId,
                    access.MembershipId, Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/property-rights/{result.PropertyRightId:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.property.manage");

        group.MapGet("/price-lists", async (Guid legalEntityId, Guid? developmentId, string? state, int? page, int? pageSize,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListPriceListsAsync(access.Tenant, legalEntityId, developmentId, state, page ?? 1, pageSize ?? 50, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.pricing.read");

        group.MapGet("/price-lists/{priceListId:guid}", async (Guid legalEntityId, Guid priceListId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetPriceListAsync(access.Tenant, legalEntityId, priceListId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.pricing.read");

        group.MapPost("/price-lists", async (Guid legalEntityId, CreatePriceListRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var id = await service.CreatePriceListAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/price-lists/{id:D}", new { id, state = "Draft" });
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.pricing.manage");

        group.MapPost("/price-lists/{priceListId:guid}/revisions", async (Guid legalEntityId, Guid priceListId, CreatePriceListRevisionRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.CreatePriceListRevisionAsync(access.Tenant, legalEntityId, priceListId,
                    access.ActorId, access.MembershipId, Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/price-lists/{priceListId:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.pricing.manage");

        group.MapPost("/price-lists/{priceListId:guid}/publish", async (Guid legalEntityId, Guid priceListId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { await service.PublishPriceListAsync(access.Tenant, legalEntityId, priceListId, access.ActorId, access.MembershipId, Correlation(http), ct); return Results.Ok(new { id = priceListId, state = "Published" }); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.pricing.manage");

        group.MapGet("/payment-plan-templates", async (Guid legalEntityId, Guid? developmentId, string? state, int? page, int? pageSize,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListPaymentPlansAsync(access.Tenant, legalEntityId, developmentId, state, page ?? 1, pageSize ?? 50, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.pricing.read");

        group.MapGet("/payment-plan-templates/{planId:guid}", async (Guid legalEntityId, Guid planId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetPaymentPlanAsync(access.Tenant, legalEntityId, planId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.pricing.read");

        group.MapPost("/payment-plan-templates", async (Guid legalEntityId, CreatePaymentPlanRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var id = await service.CreatePaymentPlanAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/payment-plan-templates/{id:D}", new { id, state = "Draft" });
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.pricing.manage");

        group.MapPost("/payment-plan-templates/{planId:guid}/revisions", async (Guid legalEntityId, Guid planId, CreatePaymentPlanRevisionRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.CreatePaymentPlanRevisionAsync(access.Tenant, legalEntityId, planId,
                    access.ActorId, access.MembershipId, Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/payment-plan-templates/{planId:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.pricing.manage");

        group.MapPost("/payment-plan-templates/{planId:guid}/publish", async (Guid legalEntityId, Guid planId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { await service.PublishPaymentPlanAsync(access.Tenant, legalEntityId, planId, access.ActorId, access.MembershipId, Correlation(http), ct); return Results.Ok(new { id = planId, state = "Published" }); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.pricing.manage");

        group.MapPost("/offers/preview", async (Guid legalEntityId, OfferPreviewRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.pricing.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            if (request.DiscountAmount > 0 && !await HasPermissionAsync(access, subjects, authorizer, "realestate.price.override", legalEntityId, ct)) return Results.Forbid();
            try { return Results.Ok(await service.PreviewOfferAsync(access.Tenant, legalEntityId, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.pricing.read");

        group.MapGet("/offers", async (Guid legalEntityId, Guid? developmentId, Guid? propertyRightId, Guid? customerPartyId,
            string? state, int? page, int? pageSize, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.offer.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListOffersAsync(access.Tenant, legalEntityId, developmentId, propertyRightId, customerPartyId, state, page ?? 1, pageSize ?? 50, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.offer.manage");

        group.MapPost("/offers", async (Guid legalEntityId, CreateOfferRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.offer.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            if (request.Terms.DiscountAmount > 0 && !await HasPermissionAsync(access, subjects, authorizer, "realestate.price.override", legalEntityId, ct)) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { var result = await service.CreateOfferAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct); return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/offers/{result.Id:D}", result); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.offer.manage");

        group.MapGet("/offers/{offerId:guid}", async (Guid legalEntityId, Guid offerId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.offer.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized();
            if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetOfferAsync(access.Tenant, legalEntityId, offerId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.offer.manage");

        group.MapPost("/offers/{offerId:guid}/revisions", async (Guid legalEntityId, Guid offerId, ReviseOfferRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.offer.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            if (request.Terms.DiscountAmount > 0 && !await HasPermissionAsync(access, subjects, authorizer, "realestate.price.override", legalEntityId, ct)) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.ReviseOfferAsync(access.Tenant, legalEntityId, offerId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.offer.manage");

        group.MapPost("/offers/{offerId:guid}/issue", async (Guid legalEntityId, Guid offerId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.offer.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.IssueOfferAsync(access.Tenant, legalEntityId, offerId, access.ActorId, access.MembershipId, Correlation(http), key, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.offer.manage");

        group.MapPost("/offers/{offerId:guid}/withdraw", async (Guid legalEntityId, Guid offerId, WithdrawOfferRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.offer.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.WithdrawOfferAsync(access.Tenant, legalEntityId, offerId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.offer.manage");

        group.MapGet("/interests", async (Guid legalEntityId, Guid? developmentId, Guid? customerPartyId, string? state,
            Guid? crmLeadId, Guid? crmOpportunityId, int? page, int? pageSize, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.inquiry.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListInquiriesAsync(access.Tenant, legalEntityId, developmentId, customerPartyId, state, crmLeadId, crmOpportunityId, page ?? 1, pageSize ?? 50, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.inquiry.manage");

        group.MapGet("/interests/{inquiryId:guid}", async (Guid legalEntityId, Guid inquiryId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.inquiry.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetInquiryAsync(access.Tenant, legalEntityId, inquiryId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.inquiry.manage");

        group.MapPost("/interests", async (Guid legalEntityId, CreateInquiryRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.inquiry.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.CreateInquiryAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/interests/{result.Id:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.inquiry.manage");

        group.MapPost("/interests/{inquiryId:guid}/qualify", async (Guid legalEntityId, Guid inquiryId, QualifyInquiryRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.inquiry.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.QualifyInquiryAsync(access.Tenant, legalEntityId, inquiryId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.inquiry.manage");

        group.MapPost("/interests/{inquiryId:guid}/close", async (Guid legalEntityId, Guid inquiryId, CloseInquiryRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.inquiry.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.CloseInquiryAsync(access.Tenant, legalEntityId, inquiryId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.inquiry.manage");

        group.MapGet("/reservations", async (Guid legalEntityId, Guid? developmentId, string? state, Guid? customerPartyId,
            string? depositState, int? page, int? pageSize, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListReservationsAsync(access.Tenant, legalEntityId, developmentId, state, customerPartyId, depositState, page ?? 1, pageSize ?? 50, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.reservation.manage");

        group.MapGet("/reservations/{reservationId:guid}", async (Guid legalEntityId, Guid reservationId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetReservationAsync(access.Tenant, legalEntityId, reservationId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.reservation.manage");

        group.MapGet("/holds/{claimId:guid}", async (Guid legalEntityId, Guid claimId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetClaimAsync(access.Tenant, legalEntityId, claimId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/holds/expire", async (Guid legalEntityId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ExpireElapsedHoldsAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId, Correlation(http), ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/reservations/{reservationId:guid}/cancel", async (Guid legalEntityId, Guid reservationId, ReleasePropertyClaimRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.CancelReservationAsync(access.Tenant, legalEntityId, reservationId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/reservations/{reservationId:guid}/dispute", async (Guid legalEntityId, Guid reservationId, DisputeReservationRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try { return Results.Ok(await service.DisputeReservationAsync(access.Tenant, legalEntityId, reservationId, access.ActorId, access.MembershipId, Correlation(http), key, request, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/holds", async (Guid legalEntityId, CreateHoldRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var command = new AcquirePropertyClaimRequest(request.DevelopmentId, request.PropertyRightIds, request.CustomerPartyId,
                    "TemporaryHold", request.HoldMinutes, request.InquiryId, request.OfferId, request.SourceReference, request.ExpectedDevelopmentVersion);
                var result = await service.AcquireClaimAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, command, ct);
                return result.Replayed ? Results.Ok(result) : Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/holds/{result.ClaimId:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/reservations", async (Guid legalEntityId, CreateReservationRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var command = new AcquirePropertyClaimRequest(request.DevelopmentId, request.PropertyRightIds, request.CustomerPartyId,
                    "Reservation", null, request.InquiryId, request.OfferId, request.SourceReference, request.ExpectedDevelopmentVersion);
                var result = await service.AcquireClaimAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, command, ct);
                return result.Replayed ? Results.Ok(result) : Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/reservations/{result.ClaimId:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/holds/{claimId:guid}/confirm", async (Guid legalEntityId, Guid claimId, ConfirmHoldRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                return Results.Ok(await service.ConfirmHoldAsync(access.Tenant, legalEntityId, claimId, access.ActorId,
                    access.MembershipId, Correlation(http), key, request, ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/reservations/{reservationId:guid}/deposit", async (Guid legalEntityId, Guid reservationId,
            LinkReservationDepositRequest request, HttpContext http, RealEstateDevelopmentService service,
            IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            if (!await HasPermissionAsync(access, subjects, authorizer, "payments.read", legalEntityId, ct)) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                return Results.Ok(await service.LinkReservationDepositAsync(access.Tenant, legalEntityId, reservationId, access.ActorId,
                    access.MembershipId, Correlation(http), key, request, ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/claims", async (Guid legalEntityId, AcquirePropertyClaimRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.AcquireClaimAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return result.Replayed ? Results.Ok(result) : Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/claims/{result.ClaimId:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapPost("/claims/{claimId:guid}/release", async (Guid legalEntityId, Guid claimId, ReleasePropertyClaimRequest request,
            HttpContext http, RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects,
            IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.reservation.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                return Results.Ok(await service.ReleaseClaimAsync(access.Tenant, legalEntityId, claimId, access.ActorId,
                    access.MembershipId, Correlation(http), key, request, ct));
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.reservation.manage");

        group.MapGet("/contracts", async (Guid legalEntityId, Guid? developmentId, string? state, string? legalEffectState,
            string? financeEffectState, Guid? propertyRightId, int? page, int? pageSize, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.ListSaleContractsAsync(access.Tenant, legalEntityId, developmentId, state, legalEffectState, financeEffectState, propertyRightId, page ?? 1, pageSize ?? 50, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.contract.read");

        group.MapPost("/contracts", async (Guid legalEntityId, CreateSaleContractRequest request, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.manage", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            var key = IdempotencyKey(http); if (key is null) return IdempotencyProblem();
            try
            {
                var result = await service.RecordSaleContractAsync(access.Tenant, legalEntityId, access.ActorId, access.MembershipId,
                    Correlation(http), key, request, ct);
                return result.State == "Disputed" ? Results.Json(result, statusCode: StatusCodes.Status202Accepted)
                    : Results.Created($"/api/v1/real-estate-development/legal-entities/{legalEntityId:D}/contracts/{result.Id:D}", result);
            }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleMutation("real-estate-development", "realestate.contract.manage");

        group.MapGet("/contracts/{contractId:guid}", async (Guid legalEntityId, Guid contractId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetSaleContractAsync(access.Tenant, legalEntityId, contractId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.contract.read");

        group.MapGet("/contracts/{contractId:guid}/installments", async (Guid legalEntityId, Guid contractId, HttpContext http,
            RealEstateDevelopmentService service, IAuthorizationSubjectStore subjects, IPermissionAuthorizer authorizer, CancellationToken ct) =>
        {
            var access = await AuthorizeAsync(http, subjects, authorizer, "realestate.contract.read", legalEntityId, ct);
            if (access is null) return Results.Unauthorized(); if (!access.Allowed) return Results.Forbid();
            try { return Results.Ok(await service.GetContractInstallmentsAsync(access.Tenant, legalEntityId, contractId, ct)); }
            catch (RealEstateDevelopmentException exception) { return Error(exception); }
        }).RequireModuleRead("real-estate-development", "realestate.contract.read");

        return app;
    }

    private static async Task<Access?> AuthorizeAsync(HttpContext http, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, string permission, Guid legalEntityId, CancellationToken ct)
    {
        if (!Guid.TryParse(http.User.FindFirstValue("tenant_id"), out var tenantValue)
            || !Guid.TryParse(http.User.FindFirstValue("membership_id"), out var membershipId)
            || !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return null;
        if (Guid.TryParse(http.User.FindFirstValue("legal_entity_id"), out var claimEntity) && claimEntity != legalEntityId)
            return new(new TenantId(tenantValue), actorId, membershipId, false);
        var tenant = new TenantId(tenantValue);
        var subject = await subjects.LoadAsync(tenant, membershipId, ct);
        return new(tenant, actorId, membershipId, subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(tenant, new LegalEntityId(legalEntityId))));
    }

    private static async Task<bool> HasPermissionAsync(Access access, IAuthorizationSubjectStore subjects,
        IPermissionAuthorizer authorizer, string permission, Guid legalEntityId, CancellationToken ct)
    {
        var subject = await subjects.LoadAsync(access.Tenant, access.MembershipId, ct);
        return subject is not null && authorizer.Authorize(subject, permission, PermissionScope.ForLegalEntity(access.Tenant, new LegalEntityId(legalEntityId)));
    }

    private static string? IdempotencyKey(HttpContext http) => string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"].FirstOrDefault()) ? null : http.Request.Headers["Idempotency-Key"].First()!;
    private static IResult IdempotencyProblem() => Results.Problem(statusCode: 400, title: "realestate.idempotency_key_required", extensions: new Dictionary<string, object?> { ["code"] = "realestate.idempotency_key_required" });
    private static IResult Error(RealEstateDevelopmentException exception) => Results.Problem(statusCode: exception.StatusCode,
        title: exception.Code, extensions: new Dictionary<string, object?> { ["code"] = exception.Code });
    private static Guid Correlation(HttpContext http) => Guid.TryParse(http.Request.Headers["X-Correlation-Id"], out var id) ? id : Guid.CreateVersion7();
    private sealed record Access(TenantId Tenant, Guid ActorId, Guid MembershipId, bool Allowed);
}
