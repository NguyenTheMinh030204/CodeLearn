using System.Security.Claims;
using System.Text;
using CodeLearn.Api.Data;
using CodeLearn.Api.Infrastructure.Serialization;
using CodeLearn.Api.Infrastructure.Storage;
using CodeLearn.Api.Middlewares;
using CodeLearn.Api.Modules.Identity;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Minio;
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

// Đăng ký MinIO Object Storage.
var minioEndpoint = builder.Configuration["MinIO:Endpoint"] ?? "localhost:9000";
var minioAccessKey = builder.Configuration["MinIO:AccessKey"] ?? "codelearn";
var minioSecretKey = builder.Configuration["MinIO:SecretKey"] ?? "Minh@030204";
var minioUseSsl = builder.Configuration.GetValue<bool>("MinIO:UseSSL");
builder.Services.AddSingleton<IMinioClient>(_ =>
    new MinioClient()
        .WithEndpoint(minioEndpoint)
        .WithCredentials(minioAccessKey, minioSecretKey)
        .WithSSL(minioUseSsl)
        .Build());
builder.Services.AddScoped<IStorageService, MinioStorageService>();

// Cấu hình xác thực JWT Bearer & phân quyền.
var jwtSecretKey = builder.Configuration["Jwt:SecretKey"]
    ?? throw new InvalidOperationException("Thiếu cấu hình Jwt:SecretKey.");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "CodeLearn.Api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "CodeLearn.Client";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(userId))
                {
                    context.Fail("Token thiếu thông tin định danh.");
                    return;
                }

                var redis = context.HttpContext.RequestServices.GetRequiredService<IRedisCacheService>();
                if (!await redis.ExistsAsync($"session:{userId}"))
                {
                    context.Fail("Phiên đăng nhập đã hết hạn hoặc bị thu hồi.");
                }
            }
        };
    });
builder.Services.AddAuthorization();

// Đăng ký các module nghiệp vụ.
builder.Services.AddIdentityModule();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new VietnamDateTimeOffsetJsonConverter());
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "CodeLearn API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập JWT Access Token"
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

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

app.MapIdentityEndpoints();

// Chạy seed dữ liệu khởi tạo (7 danh mục BR-15, ngôn ngữ BR-16, Admin mẫu) nếu bảng đã được tạo qua migration.
await DataSeeder.SeedAsync(app.Services);

app.Run();
