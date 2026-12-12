using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Erp.SharedKernel.Responses;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Erp.SharedKernel.Validation;

public static partial class RequestValidation
{
    public const string DefaultErrorCode = "VALIDATION_ERROR";

    // Validators check request shape only (no database, no caller state), so they are stateless singletons.
    public static IServiceCollection AddRequestValidators(this IServiceCollection services, Assembly assembly)
    {
        // One failure per property: the first broken rule is reported, later rules on that property are skipped.
        ValidatorOptions.Global.DefaultRuleLevelCascadeMode = CascadeMode.Stop;

        var validatorTypes = assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsGenericTypeDefinition: false } && typeof(IValidator).IsAssignableFrom(t));

        foreach (var type in validatorTypes)
        {
            foreach (var contract in type.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>)))
                services.TryAddEnumerable(ServiceDescriptor.Singleton(contract, type));
        }

        return services;
    }

    // Runs the registered IValidator<T> for every handler argument that has one, after authorization and before the
    // handler, and answers 400 with the shared ErrorResponse. Endpoints without validated arguments get no filter.
    public static TBuilder WithRequestValidation<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.AddEndpointFilterFactory(CreateFilter);

    private static EndpointFilterDelegate CreateFilter(EndpointFilterFactoryContext context, EndpointFilterDelegate next)
    {
        var parameters = context.MethodInfo.GetParameters();
        var targets = new List<(int Index, IValidator Validator)>();
        for (var i = 0; i < parameters.Length; i++)
        {
            var validatorType = typeof(IValidator<>).MakeGenericType(parameters[i].ParameterType);
            if (context.ApplicationServices.GetService(validatorType) is IValidator validator)
                targets.Add((i, validator));
        }

        if (targets.Count == 0)
            return next;

        return async invocationContext =>
        {
            foreach (var (index, validator) in targets)
            {
                var argument = invocationContext.Arguments[index];
                if (argument is null)
                    continue;

                var result = await validator.ValidateAsync(
                    new ValidationContext<object>(argument),
                    invocationContext.HttpContext.RequestAborted);

                if (!result.IsValid)
                    return Results.BadRequest(ToErrorResponse(result.Errors, invocationContext.HttpContext.TraceIdentifier));
            }

            return await next(invocationContext);
        };
    }

    // The top-level code is the rule's own UPPER_SNAKE_CASE code when every failure carries the same one (so a single
    // rule keeps a specific code such as INVALID_AMOUNT); otherwise VALIDATION_ERROR. Errors lists every failure.
    public static ErrorResponse ToErrorResponse(IReadOnlyList<ValidationFailure> failures, string? traceId)
    {
        var codes = failures
            .Select(f => ErrorCodePattern().IsMatch(f.ErrorCode ?? string.Empty) ? f.ErrorCode! : DefaultErrorCode)
            .Distinct()
            .ToList();
        var code = codes.Count == 1 ? codes[0] : DefaultErrorCode;

        var errors = failures
            .GroupBy(f => ToJsonPath(f.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        return ErrorResponse.BadRequest(failures[0].ErrorMessage, code: code, traceId: traceId, errors: errors);
    }

    private static string ToJsonPath(string? propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
            return "request";

        return string.Join('.', propertyName.Split('.').Select(segment => JsonNamingPolicy.CamelCase.ConvertName(segment)));
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]*$")]
    private static partial Regex ErrorCodePattern();
}
