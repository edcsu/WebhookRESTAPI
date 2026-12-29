
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Templates.Themes;
using SerilogTracing;
using SerilogTracing.Expressions;
using WebhookRESTAPI.Core;
using WebhookRESTAPI.Core.Security;
using WebhookRESTAPI.Data;
using WebhookRESTAPI.Features.Webhooks.Endpoints;

namespace WebhookRESTAPI
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Override("Microsoft.AspNetCore.Hosting", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.AspNetCore.Routing", LogEventLevel.Warning)
                .Enrich.WithProperty("Application", "Webhook")
                .WriteTo.Console(Formatters.CreateConsoleTextFormatter(theme: TemplateTheme.Code))
                .WriteTo.Debug()
                .WriteTo.Trace()
                .WriteTo.File("Logs/applog.log", rollingInterval: RollingInterval.Hour)
                .WriteTo.File(new CompactJsonFormatter(), "Logs/applog.json", rollingInterval: RollingInterval.Hour)
                .CreateLogger();

            using var listener = new ActivityListenerConfiguration()
                .Instrument.AspNetCoreRequests()
                .TraceToSharedLogger();

            try
            {
                Log.Information("Starting up"); 
                var builder = WebApplication.CreateBuilder(args);

                // Add services to the container.
                builder.Services.AddAuthorization();

                builder.AddApiServices();

                builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

                builder.Services.AddSerilog();
                
                builder.Services.Configure<JsonOptions>(options =>
                {
                    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
                });
                
                // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
                builder.Services.AddOpenApi();

                var app = builder.Build();
                
                // Stops startup right away if the encryption key is missing or wrong.
                var protector = app.Services.GetRequiredService<ISecretProtector>();

                app.UseSecurityHeaders();
                app.UseTrustedProxies();
                app.UseExceptionHandler();
                app.UseRouting();
                app.UseCors(ApiConstants.AllowedClients);
                app.UseRateLimiter();

                // Configure the HTTP request pipeline.
                app.MapOpenApi()
                    .WithSecurityHeadersPolicy(ApiConstants.DocsHeaderPolicy);

                app.MapScalarApiReference("/docs", options =>
                {
                    options.Title = "Webhook API";
                    options.Theme = ScalarTheme.Default;
                    options.ShowSidebar = true;
                    options.DarkMode = true;
                    options.DefaultHttpClient = new(ScalarTarget.CSharp, ScalarClient.HttpClient);
                })
                .WithSecurityHeadersPolicy(ApiConstants.DocsHeaderPolicy);

                app.UseHttpsRedirection();

                app.UseAuthorization();

                await SeedData.InitializeAsync(app.Services, protector, app.Lifetime.ApplicationStopping);

                app.MapWebhookEndpoints();

                await app.RunAsync();
            }
            // EF tools stop the app on purpose with HostAbortedException, so let that one through.
            catch (Exception exception) when (exception is not HostAbortedException)
            {
                Log.Fatal(exception, "Unknown exception");
                Environment.ExitCode = 1;
            }
            finally
            {
                Log.Information("Application completely stopped");
                Log.CloseAndFlush();
            }
        }
    }
}



