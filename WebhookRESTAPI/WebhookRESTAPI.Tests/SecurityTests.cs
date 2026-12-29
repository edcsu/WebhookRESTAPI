using System.Net;
using System.Security.Cryptography;
using Shouldly;
using WebhookRESTAPI.Core.Security;
using WebhookRESTAPI.Features.Webhooks.Deliveries;

namespace WebhookRESTAPI.Tests;

public class SecurityTests
{
    private static AesSecretProtector NewProtector() =>
        new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.20.0.1")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("::1")]
    [InlineData("::")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("2002:a00:1::1")]
    public void IsAllowed_InternalAddress_ReturnsFalse(string address)
    {
        var allowed = AddressGuard.IsAllowed(IPAddress.Parse(address), allowLoopback: false);

        allowed.ShouldBeFalse();
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("2606:4700:4700::1111")]
    public void IsAllowed_PublicAddress_ReturnsTrue(string address)
    {
        var allowed = AddressGuard.IsAllowed(IPAddress.Parse(address), allowLoopback: false);

        allowed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.0.0.1", false)]
    public void IsAllowed_LocalSettingOn_AllowsOnlyLoopback(string address, bool expected)
    {
        var allowed = AddressGuard.IsAllowed(IPAddress.Parse(address), allowLoopback: true);

        allowed.ShouldBe(expected);
    }

    [Fact]
    public void Protect_Secret_IsNotStoredAsPlainText()
    {
        var protector = NewProtector();

        var stored = protector.Protect("my-secret");

        stored.ShouldNotContain("my-secret");
        protector.Unprotect(stored).ShouldBe("my-secret");
    }

    [Fact]
    public void Unprotect_TamperedValue_Throws()
    {
        var protector = NewProtector();
        var data = Convert.FromBase64String(protector.Protect("my-secret"));
        data[^1] ^= 1;

        Func<object> act = () => protector.Unprotect(Convert.ToBase64String(data));

        Should.Throw<CryptographicException>(act);
    }

    [Fact]
    public void Unprotect_WrongKey_Throws()
    {
        var stored = NewProtector().Protect("my-secret");

        Func<object> act = () => NewProtector().Unprotect(stored);

        Should.Throw<CryptographicException>(act);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-base64!")]
    [InlineData("c2hvcnQ=")]
    public void Constructor_BadKey_Throws(string? key)
    {
        Func<object> act = () => new AesSecretProtector(key);

        Should.Throw<InvalidOperationException>(act);
    }

    [Fact]
    public void Sign_KnownInput_MatchesHmacSha256()
    {
        var signature = WebhookSigner.Sign("key", 1700000000, "{}");

        // echo -n '1700000000.{}' | openssl dgst -sha256 -hmac key
        signature.ShouldBe("sha256=9d713ed406bb7076d4123f0dc2c39d2df5c654ed4b0cd56b52c8b4c940bd63ae");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 30)]
    [InlineData(4, 120)]
    public void DelayAfter_FailedAttempt_ReturnsDelay(int attempt, int minutes)
    {
        var delay = RetrySchedule.DelayAfter(attempt);

        delay.ShouldBe(TimeSpan.FromMinutes(minutes));
    }

    [Fact]
    public void DelayAfter_FifthAttempt_ReturnsNull()
    {
        var delay = RetrySchedule.DelayAfter(5);

        delay.ShouldBeNull();
    }
}
