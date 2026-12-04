using System.Globalization;
using Aldaman.Integrations.Email;
using Aldaman.Persistence;
using Aldaman.Persistence.Migrator;
using Aldaman.Persistence.Seed;
using Aldaman.Services;
using Aldaman.Services.Configuration;
using Aldaman.Web.Constants;
using Aldaman.Web.Extensions;
using Aldaman.Web.Infrastructure;
using Aldaman.Web.Middleware;
using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;
using Microsoft.Extensions.Caching.Memory;
using Serilog;

namespace Aldaman.Web;

public class Program
{
    public static async Task Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        // Configure Serilog
        builder.Host.UseSerilog((context, loggerConfiguration) =>
            loggerConfiguration.ReadFrom.Configuration(context.Configuration));

        // Add services to the container.
        builder.Services.AddPersistence(builder.Configuration, builder.Environment.IsDevelopment());
        builder.Services.AddEmailIntegration(builder.Configuration);

        // Add Identity and Authorization
        builder.Services.AddApplicationIdentity();
        builder.Services.ConfigureApplicationCookie();
        builder.Services.AddApplicationAuthorization();

        builder.Services.AddApplicationServices();

        // MCP Services
        builder.Services.Configure<Aldaman.Services.Configuration.McpSettings>(builder.Configuration.GetSection(Aldaman.Services.Configuration.McpSettings.SectionName));
        builder.Services.AddSingleton<Aldaman.Services.Interfaces.IMcpSessionManager, Aldaman.Services.Services.McpSessionManager>();
        builder.Services.AddScoped<Aldaman.Services.Interfaces.IMcpMessageHandlerService, Aldaman.Services.Services.McpMessageHandlerService>();

        builder.Services.AddValidatorsFromAssemblyContaining<Program>();
        builder.Services.AddValidatorsFromAssemblyContaining<Aldaman.Services.Validators.Media.UpdateMediaAssetDtoValidator>();
        builder.Services.AddFluentValidationAutoValidation();
        builder.Services.AddFluentValidationClientsideAdapters();

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<Aldaman.Persistence.Interfaces.IUserContext, Aldaman.Web.Infrastructure.WebUserContext>();

        // Localization configuration
        builder.Services.AddLocalization();

        var localizationSection = builder.Configuration.GetSection(LocalizationSettings.SectionName);
        builder.Services.Configure<LocalizationSettings>(localizationSection);

        // Cache configuration
        var cacheSection = builder.Configuration.GetSection(CacheSettings.SectionName);
        builder.Services.Configure<CacheSettings>(cacheSection);
        CacheSettings cacheSettings = cacheSection.Get<CacheSettings>() ?? new CacheSettings();

        if (cacheSettings.Enabled)
        {
            builder.Services.AddMemoryCache();
        }
        else
        {
            builder.Services.AddSingleton<IMemoryCache, NoMemmoryCache>();
        }

        var localizationSettings = localizationSection.Get<LocalizationSettings>()!;
        var supportedCultures = localizationSettings.SupportedCultures
            .Select(c => new CultureInfo(c))
            .ToArray();

        builder.Services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(localizationSettings.DefaultCulture);
            options.SupportedCultures = supportedCultures;
            options.SupportedUICultures = supportedCultures;
            options.ApplyCurrentCultureToResponseHeaders = true;

            options.RequestCultureProviders.Clear();
            options.RequestCultureProviders.Add(new RouteDataRequestCultureProvider
            {
                RouteDataStringKey = "culture",
                UIRouteDataStringKey = "culture"
            });
        });

        builder.Services.AddControllersWithViews()
            .AddViewLocalization()
            .AddDataAnnotationsLocalization();

        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "RequestVerificationToken";
        });

        // Forwarded headers for reverse proxy / IIS hosting
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });

        // Configure HTTPS redirection behavior
        builder.Services.AddHttpsRedirection(options =>
        {
            if (builder.Environment.IsDevelopment())
            {
                options.RedirectStatusCode = StatusCodes.Status307TemporaryRedirect;
                options.HttpsPort = 7095;
            }
            else
            {
                options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
                options.HttpsPort = 443;
            }
        });

        WebApplication app = builder.Build();

        // Database migrations and seeding
        await DatabaseMigrator.MigrateAsync(app.Services);
        await DbSeeder.SeedAsync(app.Services);

        // Configure the HTTP request pipeline.
        app.UseForwardedHeaders();

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Home/Error");
            app.UseHsts();
        }

        app.UseMiddleware<GlobalExceptionMiddleware>();

        app.UseHttpsRedirection();

        app.UseRouting();

        // Ensure culture is in URL - redirect if missing
        // Moved after UseRouting so it can be route-aware
        app.UseMiddleware<LocalizationRedirectMiddleware>();

        app.UseRequestLocalization();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapStaticAssets();

        string cultureRegex = $"^({string.Join("|", localizationSettings.SupportedCultures)})$";
        string culturePattern = "{culture:regex(" + cultureRegex + ")}";

        // Admin and Areas
        app.MapControllerRoute(
            name: RouteConstants.AdminMediaUploadQuill,
            pattern: "Admin/Media/UploadQuill",
            defaults: new { area = "Admin", controller = "Media", action = "UploadQuill" })
            .WithStaticAssets();

        app.MapControllerRoute(
            name: RouteConstants.AreasLocalized,
            pattern: $"{culturePattern}/{{area:exists}}/{{controller=Home}}/{{action=Index}}/{{id?}}")
            .WithStaticAssets();

        // Content (Unified)
        app.MapControllerRoute(
            name: RouteConstants.ContentDetail,
            pattern: $"{culturePattern}/content/{{slug}}",
            defaults: new { controller = "Content", action = "Detail" })
            .WithStaticAssets();

        app.MapControllerRoute(
            name: RouteConstants.ContentData,
            pattern: $"{culturePattern}/content/data/{{slug}}",
            defaults: new { controller = "Content", action = "GetContentBySlug" })
            .WithStaticAssets();

        // Content Groups
        app.MapControllerRoute(
            name: RouteConstants.ContentGroupDetail,
            pattern: $"{culturePattern}/group/{{slug}}",
            defaults: new { controller = "ContentGroup", action = "Detail" })
            .WithStaticAssets();

        // Backward compatibility routes for old page and blog URLs
        app.MapControllerRoute(
            name: RouteConstants.PageDetail,
            pattern: $"{culturePattern}/page/{{slug}}",
            defaults: new { controller = "Content", action = "Detail" })
            .WithStaticAssets();

        app.MapControllerRoute(
            name: RouteConstants.BlogDetail,
            pattern: $"{culturePattern}/blog/{{slug}}",
            defaults: new { controller = "Content", action = "Detail" })
            .WithStaticAssets();

        app.MapControllerRoute(
            name: RouteConstants.BlogContent,
            pattern: $"{culturePattern}/blog/content/{{slug}}",
            defaults: new { controller = "Content", action = "GetContentBySlug" })
            .WithStaticAssets();

        // Contact
        app.MapControllerRoute(
            name: RouteConstants.ContactIndex,
            pattern: $"{culturePattern}/contact",
            defaults: new { controller = "Contact", action = "Index" })
            .WithStaticAssets();

        app.MapControllerRoute(
            name: RouteConstants.ContactSubmit,
            pattern: $"{culturePattern}/contact/send",
            defaults: new { controller = "Contact", action = "Submit" })
            .WithStaticAssets();

        app.MapControllerRoute(
            name: RouteConstants.ContactSuccess,
            pattern: $"{culturePattern}/contact/success",
            defaults: new { controller = "Contact", action = "Success" })
            .WithStaticAssets();

        // Default Route
        app.MapControllerRoute(
            name: RouteConstants.Default,
            pattern: $"{culturePattern}/{{controller=Home}}/{{action=Index}}/{{id?}}")
            .WithStaticAssets();

        app.MapControllers();
        app.Run();
    }
}