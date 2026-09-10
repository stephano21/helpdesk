using System.Security.Cryptography;
using System.Text;
using Helpdesk.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Cifra credenciales de integraciones (IMAP, SMTP, tokens de bots) antes de guardarlas.</summary>
public interface ISecretProtector
{
    string Protect(string plainText);
    string Unprotect(string cipherText);
}

/// <summary>AES-GCM con la clave de <see cref="AppOptions.EncryptionKey"/>. Formato: base64(nonce|tag|cipher).</summary>
public class AesSecretProtector : ISecretProtector
{
    private readonly byte[] _key;

    public AesSecretProtector(IOptions<AppOptions> options)
    {
        var configured = options.Value.EncryptionKey;
        if (string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException("Falta App:EncryptionKey (32 bytes en base64). Genérela con: openssl rand -base64 32");

        _key = Convert.FromBase64String(configured);
        if (_key.Length != 32)
            throw new InvalidOperationException("App:EncryptionKey debe ser de 32 bytes codificados en base64.");
    }

    public string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;

        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var plain = Encoding.UTF8.GetBytes(plainText);
        var cipher = new byte[plain.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];

        using var aes = new AesGcm(_key, tag.Length);
        aes.Encrypt(nonce, plain, cipher, tag);

        var result = new byte[nonce.Length + tag.Length + cipher.Length];
        nonce.CopyTo(result, 0);
        tag.CopyTo(result, nonce.Length);
        cipher.CopyTo(result, nonce.Length + tag.Length);
        return Convert.ToBase64String(result);
    }

    public string Unprotect(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return string.Empty;

        var raw = Convert.FromBase64String(cipherText);
        var nonceSize = AesGcm.NonceByteSizes.MaxSize;
        var tagSize = AesGcm.TagByteSizes.MaxSize;

        var nonce = raw.AsSpan(0, nonceSize);
        var tag = raw.AsSpan(nonceSize, tagSize);
        var cipher = raw.AsSpan(nonceSize + tagSize);
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(_key, tagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}
