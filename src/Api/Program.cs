using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using SatinAlma.Data;
using SatinAlma.Endpoints;
using SatinAlma.Workflow;

var builder = WebApplication.CreateBuilder(args);

// SQL Server'a geçiş: README.md, "SQL Server'a geçmek"
builder.Services.AddDbContext<AppDb>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ApproverRules>();
builder.Services.AddScoped<WorkflowEngine>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    o.SerializerOptions.Converters.Add(new UtcDateTimeConverter());
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.EnsureCreatedAsync();
    await Seed.RunAsync(db, scope.ServiceProvider.GetRequiredService<WorkflowEngine>());
}

app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api").AddEndpointFilter(async (context, next) =>
{
    try { return await next(context); }
    catch (WorkflowException e) { return Results.BadRequest(new { message = e.Message }); }
});
api.MapDocuments();
api.MapDesigner();

app.Run();

/// <summary>Tarihler veritabanında UTC durur; SQLite bunu unuttuğu için JSON'a "Z" ile yazıyoruz.</summary>
class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => reader.GetDateTime().ToUniversalTime();
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions o) =>
        writer.WriteStringValue(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
