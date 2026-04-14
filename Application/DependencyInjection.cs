using Application.Observability;
using Application.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IProductService, ProductService>();
        // Observability
        services.AddSingleton<ProductImportMetrics>();
        return services;
    }
}