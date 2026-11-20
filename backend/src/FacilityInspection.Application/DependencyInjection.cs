using FacilityInspection.Application.Masters.Equipments;
using FacilityInspection.Application.Masters.FactorySites;
using FacilityInspection.Application.Masters.Locations;
using FacilityInspection.Application.Masters.Operators;
using FacilityInspection.Application.Masters.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace FacilityInspection.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<FactorySiteService>();
        services.AddScoped<LocationService>();
        services.AddScoped<EquipmentService>();
        services.AddScoped<TemplateService>();
        services.AddScoped<OperatorService>();
        return services;
    }
}
