using CodeLearn.AI.Data;
using CodeLearn.AI.Options;
using CodeLearn.AI.Services;
using CodeLearn.Api.Modules.AI.Endpoints.Admin;
using CodeLearn.Api.Modules.AI.Endpoints.Client;
using Microsoft.Extensions.Options;

namespace CodeLearn.Api.Modules.AI;

public static class AiModuleExtensions
{
    public static IServiceCollection AddAiModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.AddScoped<IAiDbContext>(sp => sp.GetRequiredService<Data.CodeLearnDbContext>());
        services.AddHttpClient<ILlmClient, GeminiLlmClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(opts.TimeoutSeconds, 10, 120));
        });
        services.AddHttpClient<IQueryEmbeddingClient, GeminiQueryEmbeddingClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(opts.TimeoutSeconds, 10, 120));
        });
        services.AddScoped<IAiChatService, AiChatService>();
        services.AddScoped<IAdminAiService, AdminAiService>();
        return services;
    }

    public static IEndpointRouteBuilder MapAiModule(this IEndpointRouteBuilder app)
    {
        app.MapAiClientEndpoints();
        app.MapAdminAiEndpoints();
        return app;
    }
}
