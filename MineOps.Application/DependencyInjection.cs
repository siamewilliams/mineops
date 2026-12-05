using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace MineOps.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(Validation.EquipmentValidator).Assembly);
        return services;
    }
}
