using FluentValidation;
using WebhookRESTAPI.Features.Webhooks.Deliveries;
using WebhookRESTAPI.Features.Webhooks.ViewModels;

namespace WebhookRESTAPI.Features.Webhooks.Validators;

public class SubscriptionUpdateModelValidator : AbstractValidator<SubscriptionUpdateModel>
{
    public SubscriptionUpdateModelValidator(DeliveryOptions options)
    {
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
