using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Identity.Endpoints.Admin;
using CodeLearn.Api.Modules.Identity.Endpoints.Client;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.Entities;
using CodeLearn.Identity.Services.Admin;
using CodeLearn.Identity.Services.Client;
using Microsoft.AspNetCore.Identity;

namespace CodeLearn.Api.Modules.Identity;

public static class IdentityModuleExtensions
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddScoped<IIdentityDbContext>(sp => sp.GetRequiredService<CodeLearnDbContext>());

        // Dùng PasswordHasher của ASP.NET Core Identity cho bảng users thuần.
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapProfileEndpoints();
        app.MapAdminUserEndpoints();
        return app;
    }
}
