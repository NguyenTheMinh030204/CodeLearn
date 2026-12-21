using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Judge.Endpoints.Admin;
using CodeLearn.Api.Modules.Judge.Endpoints.Client;
using CodeLearn.Api.Modules.Judge.Hubs;
using CodeLearn.Api.Modules.Judge.Services;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.Services.Admin;
using CodeLearn.Judge.Services.Client;
using CodeLearn.Judge.Services.Contest;
using CodeLearn.Judge.Services.Judge;

namespace CodeLearn.Api.Modules.Judge;

public static class JudgeModuleExtensions
{
    public static IServiceCollection AddJudgeModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<Judge0Options>(configuration.GetSection(Judge0Options.SectionName));

        services.AddScoped<IJudgeDbContext>(sp => sp.GetRequiredService<CodeLearnDbContext>());
        services.AddScoped<IJudgeService, JudgeService>();
        services.AddScoped<IAdminJudgeService, AdminJudgeService>();
        services.AddScoped<IContestService, ContestService>();

        services.AddHttpClient<IJudge0Client, Judge0Client>((sp, client) =>
        {
            var timeout = configuration.GetValue<int?>("Judge0:TimeoutSeconds") ?? 30;
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeout, 5, 120));
        });

        services.AddSingleton<IJudgeHubNotifier, SignalRJudgeHubNotifier>();
        services.AddSingleton<JudgeQueueService>();
        services.AddSingleton<IJudgeSubmissionQueue>(sp => sp.GetRequiredService<JudgeQueueService>());
        services.AddHostedService(sp => sp.GetRequiredService<JudgeQueueService>());

        return services;
    }

    public static IEndpointRouteBuilder MapJudgeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapJudgeClientEndpoints();
        app.MapAdminJudgeEndpoints();
        app.MapContestClientEndpoints();
        app.MapAdminContestEndpoints();
        app.MapHub<JudgeHub>("/hubs/judge");
        return app;
    }
}
