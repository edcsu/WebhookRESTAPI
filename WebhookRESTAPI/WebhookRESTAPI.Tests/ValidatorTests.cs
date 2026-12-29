using Shouldly;
using WebhookRESTAPI.Features.Webhooks.Deliveries;
using WebhookRESTAPI.Features.Webhooks.Models;
using WebhookRESTAPI.Features.Webhooks.Validators;
using WebhookRESTAPI.Features.Webhooks.ViewModels;

namespace WebhookRESTAPI.Tests;

public class ValidatorTests
{
    private static readonly DeliveryOptions Strict = new(AllowLocalCallbacks: false);

    [Theory]
    [InlineData("https://example.com/a/rather/long/callback/path?with=a-query", true)]
    [InlineData("http://example.com/hook", false)]
    [InlineData("http://localhost:9000/hook", false)]
    [InlineData("/relative", false)]
    [InlineData("not a url", false)]
    [InlineData("", false)]
    public async Task CreateValidate_CallbackUrl_AllowsOnlyAbsoluteHttps(string url, bool expected)
    {
        var validator = new SubscriptionCreateModelValidator(Strict);
        var model = new SubscriptionCreateModel(Guid.NewGuid(), EventType.File, url, "secret");

        var result = await validator.ValidateAsync(model);

        result.IsValid.ShouldBe(expected);
    }

    [Theory]
    [InlineData("https://example.com/hook", "secret", true)]
    [InlineData("ftp://example.com/hook", "secret", false)]
    [InlineData("https://example.com/hook", "", false)]
    [InlineData("https://example.com/hook", null, false)]
    public async Task UpdateValidate_Input_ReturnsExpected(string url, string? secret, bool expected)
    {
        var validator = new SubscriptionUpdateModelValidator(Strict);

        var result = await validator.ValidateAsync(new SubscriptionUpdateModel(url, secret));

        result.IsValid.ShouldBe(expected);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public async Task UpdateValidate_SecretLength_IsCappedAt60(int length, bool expected)
    {
        var validator = new SubscriptionUpdateModelValidator(Strict);
        var model = new SubscriptionUpdateModel("https://example.com", new string('a', length));

        var result = await validator.ValidateAsync(model);

        result.IsValid.ShouldBe(expected);
    }

    [Theory]
    [InlineData(2048, true)]
    [InlineData(2049, false)]
    public async Task UpdateValidate_UrlLength_IsCappedAt2048(int length, bool expected)
    {
        var validator = new SubscriptionUpdateModelValidator(Strict);
        var url = "https://example.com/".PadRight(length, 'a');

        var result = await validator.ValidateAsync(new SubscriptionUpdateModel(url, "secret"));

        result.IsValid.ShouldBe(expected);
    }
}
