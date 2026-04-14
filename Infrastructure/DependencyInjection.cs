using Application.Observability;
using Application.Ports;
using Application.Service;
using Infrastructure.Repository;
using Infrastructure.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string sqliteConnectionString)
    {
        // Repository
        services.AddSingleton(new LongRunningTaskRepository(sqliteConnectionString));
        services.AddSingleton<IProductRepository>(new ProductRepository(sqliteConnectionString));
        
        // Services
        services.AddScoped<ILongRunningTaskService, LongRunningTaskService>();
        services.AddSingleton<IBlobStorage, BlobStorage>();
        
        return services;
    }
}

