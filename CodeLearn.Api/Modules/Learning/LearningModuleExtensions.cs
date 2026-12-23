using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Learning.Endpoints.Admin;
using CodeLearn.Api.Modules.Learning.Endpoints.Client;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.Services.Admin;
using CodeLearn.Learning.Services.Client;
using CodeLearn.Learning.Services.Roadmap;

namespace CodeLearn.Api.Modules.Learning;

public static class LearningModuleExtensions
{
    public static IServiceCollection AddLearningModule(this IServiceCollection services)
    {
        services.AddScoped<ILearningDbContext>(sp => sp.GetRequiredService<CodeLearnDbContext>());
        services.AddScoped<ILearningService, LearningService>();
        services.AddScoped<IAdminLearningService, AdminLearningService>();
        services.AddScoped<IQuizService, QuizService>();
        services.AddScoped<IAdminQuizService, AdminQuizService>();
        services.AddScoped<IRoadmapService, RoadmapService>();

        services.AddHttpClient<IYouTubeStatsClient, YouTubeStatsClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddHttpClient<ILessonEmbeddingClient, LessonEmbeddingClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }

    public static IEndpointRouteBuilder MapLearningEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapLearningClientEndpoints();
        app.MapAdminLearningEndpoints();
        app.MapQuizClientEndpoints();
        app.MapAdminQuizEndpoints();
        app.MapRoadmapClientEndpoints();
        app.MapAdminRoadmapEndpoints();
        return app;
    }
}
