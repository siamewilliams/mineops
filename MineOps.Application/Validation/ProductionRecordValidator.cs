using FluentValidation;
using MineOps.Domain.Entities;

namespace MineOps.Application.Validation;

public class ProductionRecordValidator : AbstractValidator<ProductionRecord>
{
    public ProductionRecordValidator()
    {
        RuleFor(x => x.Date)
            .NotEmpty()
            .LessThanOrEqualTo(DateTime.UtcNow.Date.AddDays(1))
            .WithMessage("Date cannot be in the future.");

        RuleFor(x => x.Shift).IsInEnum();
        RuleFor(x => x.EquipmentId).NotEmpty().WithMessage("Select the equipment used.");
        RuleFor(x => x.OreType).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Tonnes).GreaterThan(0).WithMessage("Tonnes must be greater than zero.");
        RuleFor(x => x.TargetTonnes).GreaterThan(0).WithMessage("Target tonnes must be greater than zero.");
        RuleFor(x => x.OreGrade).InclusiveBetween(0, 100).WithMessage("Ore grade must be between 0 and 100.");
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}
