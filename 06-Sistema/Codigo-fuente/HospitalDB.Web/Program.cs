using System.Globalization;
using System.Threading.RateLimiting;
using HospitalDB.Web.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;

var demoCommand = args.FirstOrDefault() == "demo-bases";
var setup = demoCommand || args.FirstOrDefault() is "preparar-permisos" or "crear-usuario" or "crear-perfiles-demo";
var builder = WebApplication.CreateBuilder(setup ? [] : args);
var localDemo = !setup && builder.Configuration.GetValue<bool>("HospitalDB:DemoLocal");
var visualStudioDemo = localDemo && builder.Configuration.GetValue<bool>("HospitalDB:CargarConfigWindows");
if (visualStudioDemo)
{
    WindowsDemoConfiguration.Apply(builder.Configuration, builder.Environment.ContentRootPath);
}
if (localDemo)
{
    builder.WebHost.ConfigureKestrel(options => options.Listen(System.Net.IPAddress.Loopback, visualStudioDemo ? 7087 : 7086));
}
var tunnel = !setup
    && !localDemo
    && Uri.TryCreate(Environment.GetEnvironmentVariable("VS_TUNNEL_URL"), UriKind.Absolute, out var tunnelUrl)
    && tunnelUrl.Scheme == Uri.UriSchemeHttps
    && tunnelUrl.IdnHost.EndsWith(".devtunnels.ms", StringComparison.OrdinalIgnoreCase)
    && tunnelUrl.UserInfo.Length == 0
    ? tunnelUrl : null;

if (tunnel is not null)
{
    var allowedHosts = builder.Configuration["AllowedHosts"] ?? "localhost;127.0.0.1";
    builder.Configuration["AllowedHosts"] = $"{allowedHosts};{tunnel.IdnHost}";
}

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Login");
    options.Conventions.AllowAnonymousToPage("/Error");
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = visualStudioDemo ? "HospitalDB.Acceso.Visual" : "HospitalDB.Acceso";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = localDemo ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.LoginPath = "/acceso";
    options.AccessDeniedPath = "/sin-permiso";
    options.ExpireTimeSpan = TimeSpan.FromHours(2);
    options.SlidingExpiration = false;
    options.EventsType = typeof(DatabaseCookieEvents);
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("acceso", context =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "local";
        return HttpMethods.IsPost(context.Request.Method)
            ? RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
              { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })
            : RateLimitPartition.GetNoLimiter(ip);
    });
});
builder.Services.AddSingleton<DatabaseConnections>();
builder.Services.AddScoped<PortalQueries>();
builder.Services.AddScoped<AccessStore>();
builder.Services.AddScoped<DatabaseCookieEvents>();
builder.Services.AddScoped<RecordWrites>();
builder.Services.AddScoped<AccessSetup>();
builder.Services.AddScoped<DemoDatabaseSetup>();

var culture = CultureInfo.GetCultureInfo("es-MX");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var app = builder.Build();
if (setup)
{
    using var scope = app.Services.CreateScope();
    Environment.ExitCode = demoCommand
        ? await scope.ServiceProvider.GetRequiredService<DemoDatabaseSetup>().RunAsync(args[1..])
        : await scope.ServiceProvider.GetRequiredService<AccessSetup>().RunAsync(args);
    return;
}

if (tunnel is not null)
{
    app.UseForwardedHeaders(new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto,
        AllowedHosts = { tunnel.IdnHost }
    });
    app.Logger.LogInformation("Enlace de HospitalDB para compartir: {Url}", tunnel.GetLeftPart(UriPartial.Authority));
}

if (!app.Environment.IsDevelopment() || tunnel is not null)
{
    app.UseExceptionHandler("/Error");
}
if (!localDemo && !app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (!localDemo) app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    if (context.User.HasClaim(WebAccess.ChangePasswordClaim, "1") &&
        !context.Request.Path.StartsWithSegments("/clave") &&
        !context.Request.Path.StartsWithSegments("/salir") &&
        !context.Request.Path.StartsWithSegments("/Error"))
    {
        context.Response.Redirect("/clave");
        return;
    }
    await next();
});
app.UseAuthorization();
app.MapRazorPages();
app.Run();
