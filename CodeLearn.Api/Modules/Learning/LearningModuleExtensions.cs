using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Learning.Endpoints.Admin;
using CodeLearn.Api.Modules.Learning.Endpoints.Client;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.Services.Admin;
using CodeLearn.Learning.Services.Client;

namespace CodeLearn.Api.Modules.Learning;

public static class LearningModuleExtensions
{
    public static IServiceCollection AddLearningModule(this IServiceCollection services)
    {
        services.AddScoped<ILearningDbContext>(sp => sp.GetRequiredService<CodeLearnDbContext>());
        services.AddScoped<ILearningService, LearningService>();
        services.AddHttpClient<IAdminLearningService, AdminLearningService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }

    public static IEndpointRouteBuilder MapLearningEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapLearningClientEndpoints();
        app.MapAdminLearningEndpoints();
        return app;
    }
}
