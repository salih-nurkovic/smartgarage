using FluentValidation;
using SmartGarage.Application.Dtos.Recommendations;

namespace SmartGarage.Application.Validators;

public sealed class RecommendationDoneRequestValidator : AbstractValidator<RecommendationDoneRequest>
{
    public RecommendationDoneRequestValidator()
    {
        RuleFor(x => x.VehicleId).GreaterThan(0).WithMessage("Izaberite vozilo.");

        RuleFor(x => x.PerformedAtMileageKm!.Value)
            .Mileage()
            .OverridePropertyName(nameof(RecommendationDoneRequest.PerformedAtMileageKm))
            .When(x => x.PerformedAtMileageKm.HasValue);
    }
}
