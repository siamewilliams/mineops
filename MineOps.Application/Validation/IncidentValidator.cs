using FluentValidation;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;

namespace MineOps.Application.Validation;

public class IncidentValidator : AbstractValidator<Incident>
{
    public IncidentValidator()
    {
        RuleFor(x => x.Reference)
            .NotEmpty().WithMessage("Incident reference is required.")
            .MaximumLength(32);

        RuleFor(x => x.Title).NotEmpty().MaximumLength(160);
        RuleFor(x => x.OccurredAtUtc)
            .NotEmpty()
            .LessThanOrEqualTo(DateTime.UtcNow.AddMinutes(5))
            .WithMessage("Occurred at cannot be in the future.");

        RuleFor(x => x.Severity).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Description)
            .NotEmpty()
            .MinimumLength(10)
            .WithMessage("Provide at least 10 characters describing the incident.");

        RuleFor(x => x.Location).MaximumLength(120);
        RuleFor(x => x.PhotoPath).MaximumLength(2048);

        RuleFor(x => x.Resolution)
            .NotEmpty()
            .When(x => x.Status is IncidentStatus.Resolved or IncidentStatus.Closed)
            .WithMessage("Resolution details are required before closing an incident.");
    }
}
