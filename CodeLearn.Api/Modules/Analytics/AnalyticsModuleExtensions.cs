using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.Services.Admin;
using CodeLearn.Analytics.Services.Client;
using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Analytics.Endpoints.Admin;
using CodeLearn.Api.Modules.Analytics.Endpoints.Client;

namespace CodeLearn.Api.Modules.Analytics;

public static class AnalyticsModuleExtensions
{
    public static IServiceCollection AddAnalyticsModule(this IServiceCollection services)
    {
        services.AddScoped<IAnalyticsDbContext>(sp => sp.GetRequiredService<CodeLearnDbContext>());
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<IAdminAnalyticsService, AdminAnalyticsService>();

        return services;
    }

    public static IEndpointRouteBuilder MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAnalyticsClientEndpoints();
        app.MapAdminAnalyticsEndpoints();
        return app;
    }
}
