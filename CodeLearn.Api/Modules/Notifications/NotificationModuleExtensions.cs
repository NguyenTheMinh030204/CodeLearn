using CodeLearn.Api.Modules.Notifications.Endpoints.Admin;
using CodeLearn.Api.Modules.Notifications.Endpoints.Client;
using CodeLearn.Api.Modules.Notifications.Hubs;
using CodeLearn.Api.Modules.Notifications.Services;
using CodeLearn.Shared.Notifications;

namespace CodeLearn.Api.Modules.Notifications;

public static class NotificationModuleExtensions
{
    public static IServiceCollection AddNotificationModule(this IServiceCollection services)
    {
        services.AddSingleton<INotificationDispatcher, NotificationDispatcher>();
        services.AddScoped<INotificationService, NotificationService>();
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationModule(this IEndpointRouteBuilder app)
    {
        app.MapNotificationClientEndpoints();
        app.MapAdminNotificationEndpoints();
        app.MapHub<NotificationHub>("/hubs/notifications");
        return app;
    }
}
