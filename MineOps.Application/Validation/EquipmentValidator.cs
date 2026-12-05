using FluentValidation;
using MineOps.Domain.Entities;

namespace MineOps.Application.Validation;

public class EquipmentValidator : AbstractValidator<Equipment>
{
    public EquipmentValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Equipment code is required.")
            .MaximumLength(32).WithMessage("Equipment code cannot exceed 32 characters.")
            .Matches(@"^[A-Za-z0-9\-_]+$").WithMessage("Use letters, numbers, hyphens or underscores only.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Equipment name is required.")
            .MaximumLength(128);

        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();

        RuleFor(x => x.Year)
            .InclusiveBetween(1980, DateTime.UtcNow.Year + 1)
            .When(x => x.Year.HasValue);

        RuleFor(x => x.OperatingHours).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Manufacturer).MaximumLength(100);
        RuleFor(x => x.Model).MaximumLength(100);
        RuleFor(x => x.SerialNumber).MaximumLength(100);
        RuleFor(x => x.Location).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(2000);

        RuleFor(x => x.NextServiceDate)
            .GreaterThanOrEqualTo(x => x.LastServiceDate!.Value)
            .When(x => x.NextServiceDate.HasValue && x.LastServiceDate.HasValue)
            .WithMessage("Next service date cannot be earlier than the last service date.");
    }
}
