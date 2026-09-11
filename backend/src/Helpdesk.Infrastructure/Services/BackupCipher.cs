using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Cifra y descifra el archivo de respaldo por bloques con AES-GCM. Va por bloques para no cargar
/// el volcado entero en memoria, y cada bloque lleva su propia etiqueta: si alguien alterara el
/// archivo en el almacén, el descifrado falla en vez de devolver datos corruptos.
/// </summary>
public static class BackupCipher
{
    /// <summary>Marca de formato. Permite reconocer el archivo y versionar el esquema.</summary>
    private static readonly byte[] Magic = "CSTDBK01"u8.ToArray();

    private const int BlockSize = 1024 * 1024;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static async Task EncryptAsync(Stream source, Stream destination, byte[] key, CancellationToken ct = default)
    {
        await destination.WriteAsync(Magic, ct);

        var plain = new byte[BlockSize];
        var cipher = new byte[BlockSize];
        var nonce = new byte[NonceSize];
        var tag = new byte[TagSize];
        var header = new byte[4];

        using var aes = new AesGcm(key, TagSize);

        while (true)
        {
            var read = await source.ReadAtLeastAsync(plain, BlockSize, throwOnEndOfStream: false, ct);
            if (read == 0) break;

            RandomNumberGenerator.Fill(nonce);
            aes.Encrypt(nonce, plain.AsSpan(0, read), cipher.AsSpan(0, read), tag);

            BinaryPrimitives.WriteInt32LittleEndian(header, read);
            await destination.WriteAsync(header, ct);
            await destination.WriteAsync(nonce, ct);
            await destination.WriteAsync(tag, ct);
            await destination.WriteAsync(cipher.AsMemory(0, read), ct);

            if (read < BlockSize) break;
        }
    }

    public static async Task DecryptAsync(Stream source, Stream destination, byte[] key, CancellationToken ct = default)
    {
        var magic = new byte[Magic.Length];
        await source.ReadExactlyAsync(magic, ct);
        if (!magic.AsSpan().SequenceEqual(Magic))
            throw new InvalidOperationException("El archivo no tiene el formato de respaldo de Custodia.");

        var header = new byte[4];
        var nonce = new byte[NonceSize];
        var tag = new byte[TagSize];
        var cipher = new byte[BlockSize];
        var plain = new byte[BlockSize];

        using var aes = new AesGcm(key, TagSize);

        while (true)
        {
            var leido = await source.ReadAtLeastAsync(header, 4, throwOnEndOfStream: false, ct);
            if (leido == 0) break;
            if (leido < 4) throw new InvalidOperationException("El respaldo está truncado.");

            var largo = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (largo is <= 0 or > BlockSize)
                throw new InvalidOperationException("El respaldo está dañado.");

            await source.ReadExactlyAsync(nonce, ct);
            await source.ReadExactlyAsync(tag, ct);
            await source.ReadExactlyAsync(cipher.AsMemory(0, largo), ct);

            aes.Decrypt(nonce, cipher.AsSpan(0, largo), tag, plain.AsSpan(0, largo));
            await destination.WriteAsync(plain.AsMemory(0, largo), ct);
        }
    }
}
