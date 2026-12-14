using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace IdentityService.Infrastructure.Messaging;

public static class MessagingExtensions
{
    /// <summary>
    /// Rejestruje klienta RabbitMQ (Aspire) i nadawcę zdarzeń integracyjnych używanego przez outbox.
    /// Przy <c>Messaging:Enabled = false</c> broker nie jest wymagany – zdarzenia są tylko logowane.
    /// </summary>
    public static IHostApplicationBuilder AddMessaging(this IHostApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection(MessagingOptions.SectionName);
        builder.Services.AddOptions<MessagingOptions>().Bind(section);

        if (section.GetValue(nameof(MessagingOptions.Enabled), defaultValue: true))
        {
            builder.AddRabbitMQClient(MessagingOptions.ConnectionName);
            builder.Services.AddSingleton<IIntegrationEventSender, RabbitMqIntegrationEventSender>();
        }
        else
        {
            builder.Services.AddSingleton<IIntegrationEventSender, LoggingIntegrationEventSender>();
        }

        return builder;
    }
}
