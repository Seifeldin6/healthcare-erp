using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.SharedKernel.Legal;

// What the caller is about to start. A consultation request additionally needs the telemedicine consent.
public enum LegalActivity
{
    NewActivity,
    ConsultationRequest
}

public sealed record LegalGateDenial(string Code, string Message, IReadOnlyList<Guid> DocumentVersionIds);

// Implemented by Core. Returns null when the caller may start the activity. Doctor, Nurse, Reception and SuperAdmin are
// never blocked: clinical and front-desk work must not stop because a new legal text was published.
public interface ILegalAcceptanceGate
{
    Task<LegalGateDenial?> CheckAsync(LegalActivity activity, CancellationToken ct);
}

public static class LegalAcceptanceGateExtensions
{
    public const string AcceptanceRequiredCode = "LEGAL_ACCEPTANCE_REQUIRED";
    public const string ConsentRequiredCode = "CONSENT_REQUIRED";
    public const string DocumentVersionIdsField = "documentVersionIds";

    // Blocks new activity until the caller accepted the required legal versions (and, for patients, granted the required
    // consents). The 403 lists the version ids to accept under errors.documentVersionIds.
    public static TBuilder RequireLegalAcceptance<TBuilder>(this TBuilder builder, LegalActivity activity = LegalActivity.NewActivity)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithErrorCodes(AcceptanceRequiredCode, ConsentRequiredCode);
        return builder.AddEndpointFilter(async (context, next) =>
        {
            var gate = context.HttpContext.RequestServices.GetRequiredService<ILegalAcceptanceGate>();
            var denial = await gate.CheckAsync(activity, context.HttpContext.RequestAborted);
            if (denial is null)
                return await next(context);

            var errors = new Dictionary<string, string[]>
            {
                [DocumentVersionIdsField] = denial.DocumentVersionIds.Select(id => id.ToString()).ToArray()
            };
            return Results.Json(
                new ErrorResponse(false, StatusCodes.Status403Forbidden, denial.Code, denial.Message, errors, context.HttpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        });
    }
}
