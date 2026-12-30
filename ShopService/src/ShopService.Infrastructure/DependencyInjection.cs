using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopService.Application.Abstractions;
using ShopService.Infrastructure.Email;
using ShopService.Infrastructure.Outbox;
using ShopService.Infrastructure.Persistence;

namespace ShopService.Infrastructure;

public static class DependencyInjection
{
    public const string DatabaseConnectionName = "ShopDb";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SmtpOptions>().BindConfiguration(SmtpOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OutboxOptions>().BindConfiguration(OutboxOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        services.AddDbContext<ShopDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString(DatabaseConnectionName)));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IDiscountCodeRepository, DiscountCodeRepository>();
        services.AddScoped<IDashboardQueries, DashboardQueries>();

        AddOutbox(services);

        return services;
    }

    private static void AddOutbox(IServiceCollection services)
    {
        services.AddScoped<IEmailService, OutboxEmailService>();
        services.AddScoped<IIntegrationEventPublisher, OutboxIntegrationEventPublisher>();
        services.AddTransient<IEmailDelivery, SmtpEmailSender>();
        services.AddHostedService<OutboxProcessor>();
    }
}
