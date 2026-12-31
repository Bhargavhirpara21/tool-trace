using FluentValidation;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Features.Tools;

/// <summary>The editable description of a tool, shared by create and update.</summary>
public interface IToolDetails
{
    string Name { get; }

    ToolType? Type { get; }

    decimal? DiameterMm { get; }

    string? Coating { get; }

    decimal MaxWearLimit { get; }

    string StorageBin { get; }

    string? Manufacturer { get; }

    string? ArticleNumber { get; }
}

public static class ToolDetailsRules
{
    /// <summary>The largest value a <c>decimal(6,3)</c> millimetre column holds.</summary>
    public const decimal MaxMillimetres = 999.999m;

    /// <summary>
    /// Shape rules only (400): lengths match the column sizes, millimetre values fit <c>decimal(6,3)</c> exactly, so a
    /// value SQL Server would round or reject never reaches it.
    /// </summary>
    public static void AddToolDetailsRules<T>(this AbstractValidator<T> validator)
        where T : IToolDetails
    {
        validator.RuleFor(tool => tool.Name).NotEmpty().MaximumLength(200);
        validator.RuleFor(tool => tool.Type).NotNull().IsInEnum();
        validator.RuleFor(tool => tool.DiameterMm).MustBeMillimetres().WithName("Diameter (mm)");
        validator.RuleFor(tool => tool.DiameterMm)
            .NotNull().WithMessage("Only a tool of the type Other can be without a diameter.")
            .When(tool => tool.Type is { } type && Tool.NeedsDiameter(type));
        validator.RuleFor(tool => tool.Coating).MaximumLength(50);
        validator.RuleFor(tool => tool.MaxWearLimit).MustBeMillimetres().WithName("Wear limit (mm)");
        validator.RuleFor(tool => tool.StorageBin).NotEmpty().MaximumLength(32);
        validator.RuleFor(tool => tool.Manufacturer).MaximumLength(100);
        validator.RuleFor(tool => tool.ArticleNumber).MaximumLength(100);
    }

    /// <summary>Copies the editable fields onto the entity (the caller has validated them).</summary>
    public static void ApplyTo(this IToolDetails details, Tool tool)
    {
        tool.Name = details.Name.Trim();
        tool.Type = details.Type!.Value;
        tool.DiameterMm = details.DiameterMm;
        tool.Coating = Optional(details.Coating);
        tool.MaxWearLimit = details.MaxWearLimit;
        tool.StorageBin = details.StorageBin.Trim();
        tool.Manufacturer = Optional(details.Manufacturer);
        tool.ArticleNumber = Optional(details.ArticleNumber);
    }

    private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static IRuleBuilderOptions<T, decimal> MustBeMillimetres<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThan(0).LessThanOrEqualTo(MaxMillimetres).PrecisionScale(6, 3, ignoreTrailingZeros: true);

    private static IRuleBuilderOptions<T, decimal?> MustBeMillimetres<T>(this IRuleBuilder<T, decimal?> rule) =>
        rule.GreaterThan(0).LessThanOrEqualTo(MaxMillimetres).PrecisionScale(6, 3, ignoreTrailingZeros: true);
}
