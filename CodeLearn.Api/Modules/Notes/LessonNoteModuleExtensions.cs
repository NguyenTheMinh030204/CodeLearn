using CodeLearn.Api.Modules.Notes.Endpoints.Client;
using CodeLearn.Api.Modules.Notes.Services;

namespace CodeLearn.Api.Modules.Notes;

public static class LessonNoteModuleExtensions
{
    public static IServiceCollection AddLessonNoteModule(this IServiceCollection services)
    {
        services.AddScoped<ILessonNoteService, LessonNoteService>();
        return services;
    }

    public static IEndpointRouteBuilder MapLessonNoteModule(this IEndpointRouteBuilder app)
    {
        app.MapLessonNoteClientEndpoints();
        return app;
    }
}
