using CodeLearn.Api.Modules.CommunityChat.Endpoints.Admin;
using CodeLearn.Api.Modules.CommunityChat.Endpoints.Client;
using CodeLearn.Api.Modules.CommunityChat.Hubs;
using CodeLearn.Api.Modules.CommunityChat.Services;
using CodeLearn.CommunityChat.Data;
using CodeLearn.CommunityChat.Services;

namespace CodeLearn.Api.Modules.CommunityChat;

public static class CommunityChatModuleExtensions
{
    public static IServiceCollection AddCommunityChatModule(this IServiceCollection services)
    {
        services.AddScoped<ICommunityChatDbContext>(sp => sp.GetRequiredService<Data.CodeLearnDbContext>());
        services.AddScoped<ICommunityChatRealtimeNotifier, CommunityChatRealtimeNotifier>();
        services.AddScoped<ICommunityChatService, CommunityChatService>();
        return services;
    }

    public static IEndpointRouteBuilder MapCommunityChatModule(this IEndpointRouteBuilder app)
    {
        app.MapCommunityChatClientEndpoints();
        app.MapCommunityChatAdminEndpoints();
        app.MapHub<CommunityChatHub>("/hubs/community-chat");
        return app;
    }
}
