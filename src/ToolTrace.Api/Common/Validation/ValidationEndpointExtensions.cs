using System.Reflection;
using FluentValidation;
using FluentValidation.Results;

namespace ToolTrace.Api.Common.Validation;

public static class ValidationEndpointExtensions
{
    /// <summary>
    /// Validates every endpoint in the group before its handler runs (NFR-1): each endpoint parameter whose
    /// type has an <see cref="IValidator{T}"/> registered is validated, and any failure short-circuits with a
    /// <c>400</c> <see cref="HttpValidationProblemDetails"/> carrying a per-field <c>errors</c> object.
    /// The decision which parameters to validate is made once per endpoint at startup, not per request,
    /// and those endpoints also advertise the 400 response in the OpenAPI document.
    /// </summary>
    public static TBuilder WithRequestValidation<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.Add(endpoint =>
        {
            MethodInfo? method = endpoint.Metadata.OfType<MethodInfo>().FirstOrDefault();
            if (method is null)
            {
                return;
            }

            IServiceProviderIsService serviceChecker = endpoint.ApplicationServices.GetRequiredService<IServiceProviderIsService>();
            ParameterInfo[] parameters = method.GetParameters();
            (int Index, Type ValidatorType)[] validated = [.. parameters
                .Select((parameter, index) => (Index: index, parameter.ParameterType))
                .Where(candidate => candidate.ParameterType is { IsByRef: false, IsPointer: false, ContainsGenericParameters: false })
                .Select(candidate => (candidate.Index, ValidatorType: typeof(IValidator<>).MakeGenericType(candidate.ParameterType)))
                .Where(candidate => serviceChecker.IsService(candidate.ValidatorType))];

            if (validated.Length == 0)
            {
                return;
            }

            endpoint.Metadata.Add(new ProducesResponseTypeMetadata(
                StatusCodes.Status400BadRequest, typeof(HttpValidationProblemDetails), ["application/problem+json"]));

            endpoint.FilterFactories.Add((_, next) => async invocation =>
            {
                List<ValidationFailure> failures = [];
                foreach ((int index, Type validatorType) in validated)
                {
                    object? argument = invocation.Arguments[index];
                    if (argument is null)
                    {
                        continue;
                    }

                    IValidator validator = (IValidator)invocation.HttpContext.RequestServices.GetRequiredService(validatorType);
                    ValidationResult result = await validator.ValidateAsync(
                        new ValidationContext<object>(argument), invocation.HttpContext.RequestAborted);
                    failures.AddRange(result.Errors);
                }

                if (failures.Count == 0)
                {
                    return await next(invocation);
                }

                Dictionary<string, string[]> errors = failures
                    .GroupBy(failure => failure.PropertyName, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).Distinct().ToArray(), StringComparer.Ordinal);

                return TypedResults.ValidationProblem(errors);
            });
        });

        return builder;
    }
}
