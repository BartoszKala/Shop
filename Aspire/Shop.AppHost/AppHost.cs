var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("shop-postgres-data")
    .WithLifetime(ContainerLifetime.Persistent);

var identityDb = postgres.AddDatabase("IdentityDb", databaseName: "shop_identity");
var shopDb = postgres.AddDatabase("ShopDb", databaseName: "shop");

var messaging = builder.AddRabbitMQ("messaging")
    .WithManagementPlugin()
    .WithDataVolume("shop-rabbitmq-data")
    .WithLifetime(ContainerLifetime.Persistent);

var customSmtpHost = builder.Configuration["Smtp:Host"];
var useCustomSmtp = !string.IsNullOrWhiteSpace(customSmtpHost);

IResourceBuilder<ContainerResource>? mailpit = null;
EndpointReference? mailpitSmtp = null;
if (!useCustomSmtp)
{
    mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.24")
        .WithHttpEndpoint(targetPort: 8025, name: "ui")
        .WithEndpoint(targetPort: 1025, name: "smtp", scheme: "tcp");
    mailpitSmtp = mailpit.GetEndpoint("smtp");
}

void ConfigureSmtp(IResourceBuilder<ProjectResource> project)
{
    if (useCustomSmtp)
    {
        project
            .WithEnvironment("Smtp__Host", customSmtpHost!)
            .WithEnvironment("Smtp__Port", builder.Configuration["Smtp:Port"] ?? "587")
            .WithEnvironment("Smtp__Security", builder.Configuration["Smtp:Security"] ?? "StartTls");

        foreach (var key in new[] { "UserName", "Password", "FromAddress", "FromName" })
        {
            var value = builder.Configuration[$"Smtp:{key}"];
            if (!string.IsNullOrWhiteSpace(value))
            {
                project.WithEnvironment($"Smtp__{key}", value);
            }
        }
    }
    else
    {
        project
            .WithEnvironment("Smtp__Host", mailpitSmtp!.Property(EndpointProperty.Host))
            .WithEnvironment("Smtp__Port", mailpitSmtp.Property(EndpointProperty.Port))
            .WithEnvironment("Smtp__Security", "None")
            .WaitFor(mailpit!);
    }
}

var identityApi = builder.AddProject<Projects.IdentityService_Api>("identity-api")
    .WithReference(identityDb).WaitFor(identityDb)
    .WithReference(messaging).WaitFor(messaging);
ConfigureSmtp(identityApi);

identityApi.WithEnvironment("Jwt__Issuer", identityApi.GetEndpoint("https"));

// Authority musi być równe Jwt:Issuer w IdentityService - stamtąd Shop API pobiera klucze JWKS
var shopApi = builder.AddProject<Projects.ShopService_Api>("shop-api")
    .WithReference(shopDb).WaitFor(shopDb)
    .WithReference(messaging).WaitFor(messaging)
    .WithEnvironment("Jwt__Authority", identityApi.GetEndpoint("https"))
    .WaitFor(identityApi);
ConfigureSmtp(shopApi);

var shopWeb = builder.AddProject<Projects.Shop_Web>("shop-web")
    .WithReference(identityApi).WaitFor(identityApi)
    .WithReference(shopApi).WaitFor(shopApi)
    .WithExternalHttpEndpoints();

// Panel właściciela oddzielony od publicznego sklepu i domyślnie bez zewnętrznych endpointów w manifestach
builder.AddProject<Projects.Shop_Admin>("shop-admin")
    .WithReference(identityApi).WaitFor(identityApi)
    .WithReference(shopApi).WaitFor(shopApi)
    .WithEnvironment("StorefrontUrl", shopWeb.GetEndpoint("https"));

builder.Build().Run();
