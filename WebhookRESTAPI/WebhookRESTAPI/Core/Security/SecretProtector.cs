using System.Security.Cryptography;
using System.Text;

namespace WebhookRESTAPI.Core.Security;

public interface ISecretProtector
{
    string Protect(string secret);

    string Unprotect(string protectedSecret);
}

/// <summary>
/// AES-256-GCM. The stored value is base64 of nonce + tag + encrypted text.
/// </summary>
public class AesSecretProtector : ISecretProtector
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public AesSecretProtector(string? base64Key)
    {
        var buffer = new byte[KeySize * 2];
        if (!Convert.TryFromBase64String(base64Key ?? string.Empty, buffer, out var length) || length != KeySize)
        {
            throw new InvalidOperationException("Encryption:Key must be 32 random bytes, base64 encoded.");
        }

        _key = buffer[..KeySize];
    }

    public string Protect(string secret)
    {
        var plain = Encoding.UTF8.GetBytes(secret);
        var result = new byte[NonceSize + TagSize + plain.Length];
        var nonce = result.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize));

        return Convert.ToBase64String(result);
    }

    public string Unprotect(string protectedSecret)
    {
        var data = Convert.FromBase64String(protectedSecret);
        if (data.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Stored secret is too short.");
        }

        var plain = new byte[data.Length - NonceSize - TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain);

        return Encoding.UTF8.GetString(plain);
    }
}
