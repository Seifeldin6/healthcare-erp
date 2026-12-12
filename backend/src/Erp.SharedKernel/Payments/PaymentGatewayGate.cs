using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.SharedKernel.Payments;

public static class PaymentGatewayGate
{
    public const string UnavailableCode = "PAYMENTS_UNAVAILABLE";

    // Only the Development mock gateway is registered today; outside Development a route that charges or refunds
    // answers 503 instead of failing on a missing service, until a real gateway adapter is registered.
    public static TBuilder RequirePaymentGateway<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (context, next) =>
        {
            if (context.HttpContext.RequestServices.GetService<IPaymentGateway>() is null)
            {
                return Results.Json(
                    new ErrorResponse(false, StatusCodes.Status503ServiceUnavailable, UnavailableCode, "Online payments are not available yet.", null, context.HttpContext.TraceIdentifier),
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return await next(context);
        });
        return builder.WithErrorCodes(UnavailableCode);
    }
}
