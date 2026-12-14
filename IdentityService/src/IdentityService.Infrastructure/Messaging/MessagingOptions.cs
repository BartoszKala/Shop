namespace IdentityService.Infrastructure.Messaging;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>Nazwa połączenia z RabbitMQ (connection string / zasób Aspire).</summary>
    public const string ConnectionName = "messaging";

    /// <summary>Gdy <c>false</c>, zdarzenia są tylko logowane (np. testy, uruchomienie bez brokera).</summary>
    public bool Enabled { get; set; } = true;
}
