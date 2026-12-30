using System.Text.Json;
using ShopService.Application.Abstractions;
using ShopService.Contracts;
using ShopService.Infrastructure.Email;
using ShopService.Infrastructure.Persistence;

namespace ShopService.Infrastructure.Outbox;

/// <summary>Dodaje wiadomość do kontekstu bez zapisu – zapisze ją Unit of Work razem ze zmianą, która wywołała zdarzenie.</summary>
internal sealed class OutboxIntegrationEventPublisher(ShopDbContext db, TimeProvider timeProvider) : IIntegrationEventPublisher
{
    public void Publish<TEvent>(TEvent integrationEvent) where TEvent : IIntegrationEvent =>
        db.OutboxMessages.Add(new OutboxMessage
        {
            Type = OutboxMessage.IntegrationEventType,
            Name = TEvent.EventName,
            Payload = JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web),
            OccurredAt = integrationEvent.OccurredAt,
            NextAttemptAt = timeProvider.GetUtcNow()
        });
}

internal sealed class OutboxEmailService(ShopDbContext db, TimeProvider timeProvider) : IEmailService
{
    public void Enqueue(string to, string subject, string htmlBody, string name = "email")
    {
        var now = timeProvider.GetUtcNow();
        db.OutboxMessages.Add(new OutboxMessage
        {
            Type = OutboxMessage.EmailType,
            Name = name,
            Payload = JsonSerializer.Serialize(new EmailMessage(to, subject, htmlBody), JsonSerializerOptions.Web),
            OccurredAt = now,
            NextAttemptAt = now
        });
    }
}
