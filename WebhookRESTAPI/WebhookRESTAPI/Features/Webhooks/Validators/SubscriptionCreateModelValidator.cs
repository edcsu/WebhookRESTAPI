using FluentValidation;
using WebhookRESTAPI.Features.Webhooks.Deliveries;
using WebhookRESTAPI.Features.Webhooks.ViewModels;

namespace WebhookRESTAPI.Features.Webhooks.Validators;

public class SubscriptionCreateModelValidator : AbstractValidator<SubscriptionCreateModel>
{
    public SubscriptionCreateModelValidator(DeliveryOptions options)
    {
        RuleFor(sub => sub.SubscriberId).NotEmpty();

        RuleFor(sub => sub.EventType).IsInEnum();

        RuleFor(sub => sub.CallbackUrl)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(2048)
            .Must(options.IsAllowedCallbackUrl)
            .WithMessage("CallbackUrl must be an absolute HTTPS URL");

        RuleFor(sub => sub.Secret)
            .NotEmpty()
            .MaximumLength(60);
    }
}
