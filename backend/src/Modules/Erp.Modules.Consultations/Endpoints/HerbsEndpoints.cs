using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Endpoints;

public static class HerbsEndpoints
{
    public static IEndpointRouteBuilder MapHerbsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/consultations/herbs");

        group.MapGet("/", GetHerbs)
            .RequireAuthorization()
            .WithName("GetHerbs")
            .Produces<PagedResult<HerbResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapGet("/{id:guid}", GetHerbById)
            .RequireAuthorization()
            .WithName("GetHerbById")
            .WithErrorCodes("HERB_NOT_FOUND")
            .Produces<HerbResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        // The herbs catalog is platform-wide prescription reference data: only the platform owner adds entries.
        group.MapPost("/", CreateHerb)
            .RequireAuthorization(Policies.SuperAdmin)
            .WithName("CreateHerb")
            .Produces<HerbResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> GetHerbs(
        [AsParameters] PagedRequest pagedRequest,
        string? search,
        bool? isApprovedForPrescription,
        ConsultationsDbContext db,
        CancellationToken ct)
    {
        var query = db.HerbsCatalog.AsNoTracking().Where(h => !h.IsDeleted);

        if (isApprovedForPrescription.HasValue)
            query = query.Where(h => h.IsApprovedForPrescription == isApprovedForPrescription.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(h =>
                EF.Functions.ILike(h.ScientificName, $"%{term}%") ||
                EF.Functions.ILike(h.ArabicCommonName, $"%{term}%") ||
                EF.Functions.ILike(h.EnglishCommonName, $"%{term}%"));
        }

        query = query.OrderBy(h => h.EnglishCommonName);

        var result = await query
            .Select(h => new HerbResponse(
                h.Id,
                h.ScientificName,
                h.ArabicCommonName,
                h.EnglishCommonName,
                h.ActiveIngredients,
                h.ContraindicationsJson,
                h.StandardPreparationForms,
                h.IsApprovedForPrescription))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetHerbById(
        Guid id,
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var herb = await db.HerbsCatalog
            .AsNoTracking()
            .Where(h => h.Id == id && !h.IsDeleted)
            .Select(h => new HerbResponse(
                h.Id,
                h.ScientificName,
                h.ArabicCommonName,
                h.EnglishCommonName,
                h.ActiveIngredients,
                h.ContraindicationsJson,
                h.StandardPreparationForms,
                h.IsApprovedForPrescription))
            .FirstOrDefaultAsync(ct);

        if (herb is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested herb could not be found.", code: "HERB_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        return Results.Ok(herb);
    }

    private static async Task<IResult> CreateHerb(
        CreateHerbRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var contraindications = string.IsNullOrWhiteSpace(request.ContraindicationsJson) ? "[]" : request.ContraindicationsJson;

        var herb = HerbsCatalog.Create(
            request.ScientificName,
            request.ArabicCommonName,
            request.EnglishCommonName,
            request.ActiveIngredients,
            contraindications,
            request.StandardPreparationForms,
            request.IsApprovedForPrescription);

        db.HerbsCatalog.Add(herb);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            null,
            ModuleNames.Consultations,
            nameof(HerbsCatalog),
            herb.Id.ToString(),
            "CreateHerb",
            null,
            JsonSerializer.Serialize(new { herb.ScientificName, herb.EnglishCommonName, herb.IsApprovedForPrescription }),
            null,
            ct);

        var response = new HerbResponse(
            herb.Id,
            herb.ScientificName,
            herb.ArabicCommonName,
            herb.EnglishCommonName,
            herb.ActiveIngredients,
            herb.ContraindicationsJson,
            herb.StandardPreparationForms,
            herb.IsApprovedForPrescription);

        return Results.Created($"/api/consultations/herbs/{herb.Id}", response);
    }

    public sealed record HerbResponse(
        Guid Id,
        string ScientificName,
        string ArabicCommonName,
        string EnglishCommonName,
        string? ActiveIngredients,
        string ContraindicationsJson,
        string? StandardPreparationForms,
        bool IsApprovedForPrescription);

    public sealed record CreateHerbRequest(
        string ScientificName,
        string ArabicCommonName,
        string EnglishCommonName,
        string? ActiveIngredients,
        string? ContraindicationsJson,
        string? StandardPreparationForms,
        bool IsApprovedForPrescription = true);
}
