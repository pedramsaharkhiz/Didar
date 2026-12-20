using Crm.Worker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Crm")
    ?? throw new InvalidOperationException("ConnectionStrings:Crm is missing");
var webhookUrl = builder.Configuration["Webhook:Url"]
    ?? throw new InvalidOperationException("Webhook:Url is missing");

builder.Services.AddHttpClient("webhook", client => client.Timeout = TimeSpan.FromSeconds(10));

builder.Services.AddSingleton<IHostedService>(sp => new DeliveryWorker(
    "Notification",
    new NotificationHandler(connectionString),
    connectionString,
    sp.GetRequiredService<ILogger<DeliveryWorker>>()));

builder.Services.AddSingleton<IHostedService>(sp => new DeliveryWorker(
    "Webhook",
    new WebhookHandler(connectionString, sp.GetRequiredService<IHttpClientFactory>().CreateClient("webhook"), webhookUrl),
    connectionString,
    sp.GetRequiredService<ILogger<DeliveryWorker>>()));

builder.Build().Run();
