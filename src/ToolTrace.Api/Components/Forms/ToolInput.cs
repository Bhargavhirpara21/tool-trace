using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Components.Forms;

/// <summary>
/// What the form of a tool holds while somebody types. It checks nothing: the request it becomes goes through the same
/// validator as one that comes through the API.
/// </summary>
public sealed class ToolInput
{
    public string ToolNumber { get; set; } = "";

    public string Name { get; set; } = "";

    public ToolType? Type { get; set; }

    public decimal? DiameterMm { get; set; }

    public string? Coating { get; set; }

    public decimal? MaxWearLimit { get; set; }

    public string StorageBin { get; set; } = "";

    public string? Manufacturer { get; set; }

    public string? ArticleNumber { get; set; }

    /// <summary>The form filled in with <paramref name="tool"/>, without its number: that one belongs to one tool only.</summary>
    public static ToolInput Of(ToolResponse tool) => new()
    {
        Name = tool.Name,
        Type = tool.Type,
        DiameterMm = tool.DiameterMm,
        Coating = tool.Coating,
        MaxWearLimit = tool.MaxWearLimit,
        StorageBin = tool.StorageBin,
        Manufacturer = tool.Manufacturer,
        ArticleNumber = tool.ArticleNumber,
    };

    public CreateToolRequest ToCreateRequest() => new(
        BusinessNumber.Normalize(ToolNumber), Name, Type, DiameterMm ?? 0, Coating, MaxWearLimit ?? 0, StorageBin,
        Manufacturer, ArticleNumber);

    public UpdateToolRequest ToUpdateRequest() => new(
        Name, Type, DiameterMm ?? 0, Coating, MaxWearLimit ?? 0, StorageBin, Manufacturer, ArticleNumber);
}
