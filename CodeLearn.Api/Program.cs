using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using CodeLearn.Api.Data;
using CodeLearn.Api.Infrastructure;
using CodeLearn.Api.Middlewares;
using CodeLearn.Api.Modules.Audit.Endpoints;
using CodeLearn.Api.Modules.Audit.Interceptors;
using CodeLearn.Api.Modules.Audit.Services;
using CodeLearn.Api.Modules.Analytics;
using CodeLearn.Api.Modules.Identity;
using CodeLearn.Api.Modules.Judge;
using CodeLearn.Api.Modules.Learning;
using CodeLearn.Api.Modules.Notifications;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Minio;
using StackExchange.Redis;

LoadDotEnv();

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Thiếu cấu hình ConnectionStrings:DefaultConnection.");

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<AuditSaveChangesInterceptor>();

builder.Services.AddDbContext<CodeLearnDbContext>((sp, options) =>
    options.UseNpgsql(connectionString, npgsql => npgsql.UseVector())
        .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()));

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
var minioAccessKey = builder.Configuration["MinIO:AccessKey"]
    ?? throw new InvalidOperationException("Thiếu cấu hình MinIO:AccessKey.");
var minioSecretKey = builder.Configuration["MinIO:SecretKey"]
    ?? throw new InvalidOperationException("Thiếu cấu hình MinIO:SecretKey.");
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
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) &&
                    (path.StartsWithSegments("/hubs/judge") || path.StartsWithSegments("/hubs/notifications")))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var userIdRaw = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var sessionId = context.Principal?.FindFirstValue("sid");
                if (!Guid.TryParse(userIdRaw, out var parsedUserId) || string.IsNullOrEmpty(sessionId))
                {
                    context.Fail("Token thiếu thông tin định danh phiên.");
                    return;
                }

                var tokenService = context.HttpContext.RequestServices.GetRequiredService<CodeLearn.Identity.Services.Client.ITokenService>();
                try
                {
                    if (!await tokenService.IsSessionValidAsync(parsedUserId, sessionId))
                    {
                        context.Fail("Phiên đăng nhập đã hết hạn hoặc bị thu hồi.");
                    }
                }
                catch (RedisException)
                {
                    throw new AppException(
                        "Hệ thống phiên đăng nhập tạm thời gián đoạn.",
                        StatusCodes.Status503ServiceUnavailable,
                        "SERVICE_UNAVAILABLE");
                }
            }
        };
    });
builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://localhost:3000"];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) =>
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Quá nhiều yêu cầu",
            Detail = "Bạn đã gửi quá nhiều yêu cầu trong thời gian ngắn. Vui lòng thử lại sau.",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["errorCode"] = "RATE_LIMIT_EXCEEDED";
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(problem, ct);
    };

    options.AddPolicy("auth-sensitive", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
});

// Đăng ký các module nghiệp vụ.
builder.Services.AddIdentityModule();
builder.Services.AddLearningModule();
builder.Services.AddJudgeModule(builder.Configuration);
builder.Services.AddAnalyticsModule();
builder.Services.AddNotificationModule();
builder.Services.AddSignalR();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.Configure<AuditRetentionOptions>(
    builder.Configuration.GetSection("AuditRetention"));
builder.Services.AddHostedService<AuditLogCleanupService>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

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
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AuditLoggingMiddleware>();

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
app.MapLearningEndpoints();
app.MapJudgeEndpoints();
app.MapAnalyticsEndpoints();
app.MapAdminAuditLogEndpoints();
app.MapNotificationModule();

app.Run();

static void LoadDotEnv()
{
    var envPath = FindDotEnvPath(Directory.GetCurrentDirectory())
        ?? FindDotEnvPath(AppContext.BaseDirectory);
    if (envPath is null) return;

    foreach (var rawLine in File.ReadAllLines(envPath))
    {
        var line = rawLine.Trim();
        if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;

        var idx = line.IndexOf('=');
        if (idx <= 0) continue;

        var key = line[..idx].Trim();
        var value = line[(idx + 1)..].Trim().Trim('"');
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }
}

static string? FindDotEnvPath(string startDirectory)
{
    var dir = new DirectoryInfo(startDirectory);
    for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
    {
        var direct = Path.Combine(dir.FullName, ".env");
        if (File.Exists(direct)) return direct;

        var backendEnv = Path.Combine(dir.FullName, "CodeLearn_Backend", ".env");
        if (File.Exists(backendEnv)) return backendEnv;
    }
    return null;
}
