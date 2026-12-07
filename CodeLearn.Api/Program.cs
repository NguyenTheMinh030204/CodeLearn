using CodeLearn.Api.Middlewares;
using CodeLearn.Api.Data;
using CodeLearn.Identity.Entities;
using CodeLearn.Shared.Caching;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Thiếu cấu hình ConnectionStrings:DefaultConnection.");

builder.Services.AddDbContext<CodeLearnDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));

// Đặt AbortOnConnectFail = false để API vẫn khởi động được khi Redis chưa sẵn sàng.
var redisConnection = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6380";
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var config = ConfigurationOptions.Parse(redisConnection);
    config.AbortOnConnectFail = false;
    return ConnectionMultiplexer.Connect(config);
});
builder.Services.AddScoped<IRedisCacheService, RedisCacheService>();

// Dùng PasswordHasher của ASP.NET Core Identity cho bảng users thuần.
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.MapGet("/health", async (CodeLearnDbContext db, IConnectionMultiplexer redis) =>
{
    var dbOk = await db.Database.CanConnectAsync();
    var redisOk = redis.IsConnected;
    return Results.Ok(new
    {
        status = dbOk && redisOk ? "Healthy" : "Degraded",
        postgres = dbOk ? "Connected" : "Disconnected",
        redis = redisOk ? "Connected" : "Disconnected",
        timestamp = DateTimeOffset.UtcNow
    });
})
.WithName("HealthCheck");

// Chạy seed dữ liệu khởi tạo (7 danh mục BR-15, ngôn ngữ BR-16, Admin mẫu) nếu bảng đã được tạo qua migration.
await DataSeeder.SeedAsync(app.Services);

app.Run();
