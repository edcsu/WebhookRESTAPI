using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using WebhookRESTAPI.Core;
using WebhookRESTAPI.Core.Extensions;
using WebhookRESTAPI.Core.Security;
using WebhookRESTAPI.Data;
using WebhookRESTAPI.Features.Webhooks.Deliveries;
using WebhookRESTAPI.Features.Webhooks.Models;
using WebhookRESTAPI.Features.Webhooks.ViewModels;

namespace WebhookRESTAPI.Features.Webhooks.Endpoints
{
    public static class WebhookEndpoints
    {
        public static void MapWebhookEndpoints(this WebApplication app)
        {
            const string groupName = "Webhooks";
            var group = app.MapGroup("api/webhooks");

            group.MapPost("/{eventType}", async (
                string eventType,
                [FromServices] DeliveryScheduler scheduler,
                HttpRequest request,
                CancellationToken cancellationToken) =>
            {
                if (string.IsNullOrWhiteSpace(eventType))
                {
                    return Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            { "eventType",
                                [
                                    "eventType cannot be null empty or whitespace"
                                ]
                            }
                        });
                }

                var eventTypeNames = Enum.GetNames<EventType>().ToList();
                if (!eventTypeNames.Contains(eventType))
                {
                    return Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            { "eventType",
                                [
                                    $"These are the accepted event types: {eventTypeNames.StringJoin(",")}"
                                ]
                            }
                        });
                }

                using var stream = new StreamReader(request.Body);
                var requestBody = await stream.ReadToEndAsync(cancellationToken);
                
                if (string.IsNullOrWhiteSpace(requestBody))
                {
                    return Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            { "eventType",
                                [
                                    "Request body is missing"
                                ]
                            }
                        }
                    );
                }

                await scheduler.SaveEventAsync(Enum.Parse<EventType>(eventType), requestBody, cancellationToken);

                return Results.Ok();
            })
            .WithTags(groupName)
            .WithDescription("Creates a webhook event")
            .WithSummary("Create a webhook event")
            .RequireRateLimiting(RateLimiting.Events)
            .Produces(StatusCodes.Status429TooManyRequests)
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable);
            
            group.MapPost("/subscribe", async (
                [FromBody] SubscriptionCreateModel createModel,
                [FromServices] ApplicationDbContext dbContext,
                [FromServices] IValidator<SubscriptionCreateModel> subscriptionCreateModelValidator,
                [FromServices] ISecretProtector protector,
                [FromServices] TimeProvider timeProvider,
                HttpRequest request,
                CancellationToken cancellationToken) =>
            {
                var validationResult = await subscriptionCreateModelValidator.ValidateAsync(createModel, cancellationToken);
                if (!validationResult.IsValid)
                {
                    return Results.ValidationProblem(validationResult.ToDictionary());
                }

                var newSubscription = new Subscription
                {
                    SubscriberId = createModel.SubscriberId,
                    EventType = createModel.EventType,
                    CallbackUrl = createModel.CallbackUrl,
                    Secret = protector.Protect(createModel.Secret!),
                    SecretIsProtected = true,
                    IsActive = true,
                    CreatedAt = timeProvider.GetUtcNow(),
                    LastUpdated = timeProvider.GetUtcNow(),
                };

                var createdSubscription= await dbContext.Subscriptions.AddAsync(newSubscription, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);

                var savedSubscription = new SubscriptionViewModel(
                    createdSubscription.Entity.Id,
                    createdSubscription.Entity.SubscriberId, 
                    createdSubscription.Entity.EventType, 
                    createdSubscription.Entity.CallbackUrl);
                
                return Results.Ok(savedSubscription);
            })
            .WithTags(groupName)
            .WithDescription("Creates a subscription to a webhook event")
            .WithSummary("Create a subscription")
            .RequireRateLimiting(RateLimiting.Subscriptions)
            .Produces(StatusCodes.Status429TooManyRequests)
            .Produces<SubscriptionViewModel>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable);
            
            group.MapGet("/{subscriberId:guid}", async (
                Guid subscriberId,
                [FromServices] ApplicationDbContext dbContext,
                HttpRequest request,
                CancellationToken cancellationToken) =>
            {
                if (Guid.Empty == subscriberId)
                {
                    return Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            { "subscriberId",
                                [
                                    "Subscriber Id is empty"
                                ]
                            }
                        });
                }

                var subscriptions= await dbContext.Subscriptions
                    .Where(sub => sub.SubscriberId == subscriberId && sub.IsActive)
                    .OrderByDescending(item => item.CreatedAt)
                    .Select(it => new SubscriptionViewModel(
                        it.Id,
                        it.SubscriberId, 
                        it.EventType, 
                        it.CallbackUrl))
                    .ToListAsync(cancellationToken);

                return Results.Ok(subscriptions);
            })
            .WithTags(groupName)
            .WithDescription("Gets a list subscriptions based on the subscriber.")
            .WithSummary("Get subscriptions")
            .RequireRateLimiting(RateLimiting.Subscriptions)
            .Produces(StatusCodes.Status429TooManyRequests)
            .Produces<List<SubscriptionViewModel>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable);
            
            group.MapDelete("/{subscriptionId:guid}", async (
                Guid subscriptionId,
                [FromServices] ApplicationDbContext dbContext,
                [FromServices] TimeProvider timeProvider,
                HttpRequest request,
                CancellationToken cancellationToken) =>
            {
                if (Guid.Empty == subscriptionId)
                {
                    return Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            { "subscriptionId",
                                [
                                    "subscription Id is empty"
                                ]
                            }
                        });
                }

                var subscription= await dbContext.Subscriptions
                                            .FirstOrDefaultAsync(sub => sub.Id == subscriptionId && sub.IsActive, cancellationToken);
                if (subscription is null)
                    return Results.NotFound();
                
                subscription.IsActive = false;
                subscription.LastUpdated = timeProvider.GetUtcNow();

                await dbContext.SaveChangesAsync(cancellationToken);

                return Results.Ok();
            })
            .WithTags(groupName)
            .WithDescription("Deletes a subscription")
            .WithSummary("Delete subscription")
            .RequireRateLimiting(RateLimiting.Subscriptions)
            .Produces(StatusCodes.Status429TooManyRequests)
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable);
            
            group.MapPut("/{subscriptionId:guid}", async (
                Guid subscriptionId,
                [FromBody] SubscriptionUpdateModel updateModel,
                [FromServices] ApplicationDbContext dbContext,
                [FromServices] IValidator<SubscriptionUpdateModel> subscriptionUpdateModelValidator,
                [FromServices] ISecretProtector protector,
                [FromServices] TimeProvider timeProvider,
                HttpRequest request,
                CancellationToken cancellationToken) =>
            {
                if (Guid.Empty == subscriptionId)
                {
                    return Results.ValidationProblem(
                        new Dictionary<string, string[]>
                        {
                            { "subscriptionId",
                                [
                                    "subscription Id is empty"
                                ]
                            }
                        });
                }
                
                var validationResult = await subscriptionUpdateModelValidator.ValidateAsync(updateModel, cancellationToken);
                if (!validationResult.IsValid)
                {
                    return Results.ValidationProblem(validationResult.ToDictionary());
                }
                
                var subscription= await dbContext.Subscriptions
                                            .FirstOrDefaultAsync(sub => sub.Id == subscriptionId && sub.IsActive, cancellationToken);
                if (subscription is null)
                    return Results.NotFound();
                
                subscription.CallbackUrl = updateModel.CallbackUrl;
                subscription.Secret = protector.Protect(updateModel.Secret!);
                subscription.SecretIsProtected = true;
                subscription.LastUpdated = timeProvider.GetUtcNow();

                await dbContext.SaveChangesAsync(cancellationToken);

                return Results.Ok();
            })
            .WithTags(groupName)
            .WithDescription("Updates a subscription")
            .WithSummary("Update a subscription")
            .RequireRateLimiting(RateLimiting.Subscriptions)
            .Produces(StatusCodes.Status429TooManyRequests)
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
