using CodeLearn.Api.Modules.Bookmarks.Endpoints.Client;
using CodeLearn.Api.Modules.Bookmarks.Services;

namespace CodeLearn.Api.Modules.Bookmarks;

public static class BookmarkModuleExtensions
{
    public static IServiceCollection AddBookmarkModule(this IServiceCollection services)
    {
        services.AddScoped<IBookmarkService, BookmarkService>();
        return services;
    }

    public static IEndpointRouteBuilder MapBookmarkModule(this IEndpointRouteBuilder app)
    {
        app.MapBookmarkClientEndpoints();
        return app;
    }
}
