using Crm.Api.Activities;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Crm")
    ?? throw new InvalidOperationException("ConnectionStrings:Crm is missing");

builder.Services.AddSingleton(new ActivityService(connectionString));

var app = builder.Build();

app.MapPost("/api/activities", async (
    [FromHeader(Name = "X-Tenant-Id")] int tenantId,
    RegisterActivityRequest request,
    ActivityService service) =>
{
    if (string.IsNullOrWhiteSpace(request.RequestKey) || request.RequestKey.Length > 100)
        return Results.BadRequest("requestKey is required (max 100 characters).");
    if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 200)
        return Results.BadRequest("title is required (max 200 characters).");

    var result = await service.RegisterAsync(tenantId, request);
    var body = new { activityId = result.ActivityId, createdAt = result.CreatedAt };

    return result.Status switch
    {
        RegisterStatus.Created => Results.Created($"/api/activities/{result.ActivityId}", body),
        RegisterStatus.AlreadyExists => Results.Ok(body),
        RegisterStatus.ContactNotFound => Results.NotFound("Contact not found in this tenant."),
        RegisterStatus.KeyReusedWithDifferentData => Results.Conflict("This requestKey was already used with different data."),
        _ => Results.StatusCode(500),
    };
});

app.MapGet("/health", () => Results.Ok("ok"));

if (app.Environment.IsDevelopment())
{
    app.MapPost("/dev/webhook-receiver", (HttpRequest request, ILogger<Program> logger) =>
    {
        logger.LogInformation("Webhook received, Idempotency-Key = {Key}", request.Headers["Idempotency-Key"].ToString());
        return Results.Ok();
    });
}

app.Run();

public partial class Program;
