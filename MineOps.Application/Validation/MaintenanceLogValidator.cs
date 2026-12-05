using FluentValidation;
using MineOps.Domain.Entities;

namespace MineOps.Application.Validation;

public class MaintenanceLogValidator : AbstractValidator<MaintenanceLog>
{
    public MaintenanceLogValidator()
    {
        RuleFor(x => x.EquipmentId).NotEmpty().WithMessage("Select the equipment serviced.");
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.PerformedAtUtc)
            .NotEmpty()
            .LessThanOrEqualTo(DateTime.UtcNow.AddMinutes(5))
            .WithMessage("Performed at cannot be in the future.");

        RuleFor(x => x.Description)
            .NotEmpty()
            .MinimumLength(5)
            .WithMessage("Describe the work performed.");

        RuleFor(x => x.Cost).GreaterThanOrEqualTo(0);
        RuleFor(x => x.OperatingHours).GreaterThanOrEqualTo(0).When(x => x.OperatingHours.HasValue);
        RuleFor(x => x.PerformedBy).MaximumLength(100);
        RuleFor(x => x.Vendor).MaximumLength(100);
    }
}
