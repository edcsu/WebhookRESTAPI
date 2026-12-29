using Microsoft.EntityFrameworkCore;
using FluentValidation;
using WebhookRESTAPI.Core.Security;
using WebhookRESTAPI.Features.Webhooks.Deliveries;
using WebhookRESTAPI.Data;
using WebhookRESTAPI.Features.Webhooks.Validators;
using WebhookRESTAPI.Features.Webhooks.ViewModels;

namespace WebhookRESTAPI.Core
{
    public static class ConfigureServices
    {
        /// <summary>
        /// Add services
        /// </summary>
        /// <param name="builder"></param>
        public static void AddApiServices(this WebApplicationBuilder builder)
        {
            var configuration = builder.Configuration;

            builder.Services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"), opts =>
                {
                    opts.EnableRetryOnFailure();
                });
            });

            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddSingleton<ISecretProtector>(_ => new AesSecretProtector(configuration["Encryption:Key"]));
            builder.Services.AddSingleton(DeliveryOptions.From(configuration, builder.Environment));
            builder.AddDelivery();

            builder.Services.AddProblemDetails();
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
            builder.Services.AddApiRateLimiting(configuration);

            builder.Services.AddSecurityHeaderPolicies()
                .SetDefaultPolicy(policy => policy.AddDefaultApiSecurityHeaders())
                .AddPolicy(ApiConstants.DocsHeaderPolicy, policy => policy
                    .AddDefaultSecurityHeaders()
                    .AddContentSecurityPolicy(csp =>
                    {
                        csp.AddDefaultSrc().Self();
                        csp.AddScriptSrc().Self().UnsafeInline();
                        csp.AddStyleSrc().Self().UnsafeInline();
                        csp.AddImgSrc().Self().Data();
                        csp.AddFontSrc().Self().Data();
                        csp.AddObjectSrc().None();
                        csp.AddFrameAncestors().None();
                    }));

            builder.Services.AddScoped<IValidator<SubscriptionCreateModel>, SubscriptionCreateModelValidator>();
            
            builder.Services.AddScoped<IValidator<SubscriptionUpdateModel>, SubscriptionUpdateModelValidator>();

            builder.Services.AddCors(options =>
            {
                options.AddPolicy(ApiConstants.AllowedClients, policy =>
                {
                    policy
                    .AllowAnyOrigin()
                    .AllowAnyMethod()
                    .AllowAnyHeader();
                });
            });
        }

        private static void AddDelivery(this WebApplicationBuilder builder)
        {
            builder.Services.AddScoped<DeliveryScheduler>();
            builder.Services.AddScoped<DeliveryProcessor>();
            builder.Services.AddHostedService<DeliveryWorker>();

            builder.Services.AddHttpClient(DeliveryProcessor.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
                // Callback URLs can carry tokens, so they are not logged.
                .RemoveAllLoggers()
                .ConfigurePrimaryHttpMessageHandler(services =>
                {
                    var allowLocal = services.GetRequiredService<DeliveryOptions>().AllowLocalCallbacks;
                    return new SocketsHttpHandler
                    {
                        AllowAutoRedirect = false,
                        UseProxy = false,
                        ConnectCallback = (context, cancellationToken) =>
                            AddressGuard.ConnectAsync(context, allowLocal, cancellationToken)
                    };
                });
        }
    }
}
