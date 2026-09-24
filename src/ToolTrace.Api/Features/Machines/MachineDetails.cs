using FluentValidation;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Api.Features.Machines;

/// <summary>The editable description of a machine, shared by create and update.</summary>
public interface IMachineDetails
{
    string Name { get; }

    MachineType? Type { get; }

    MachineStatus? Status { get; }

    string Location { get; }
}

public static class MachineDetailsRules
{
    /// <summary>Shape rules only (400); lengths match the column sizes.</summary>
    public static void AddMachineDetailsRules<T>(this AbstractValidator<T> validator)
        where T : IMachineDetails
    {
        validator.RuleFor(machine => machine.Name).NotEmpty().MaximumLength(200);
        validator.RuleFor(machine => machine.Type).NotNull().IsInEnum();
        validator.RuleFor(machine => machine.Status).IsInEnum();
        validator.RuleFor(machine => machine.Location).NotEmpty().MaximumLength(100);
    }

    /// <summary>Copies the editable fields onto the entity; an absent status keeps the current one.</summary>
    public static void ApplyTo(this IMachineDetails details, Machine machine)
    {
        machine.Name = details.Name.Trim();
        machine.Type = details.Type!.Value;
        machine.Status = details.Status ?? machine.Status;
        machine.Location = details.Location.Trim();
    }
}
