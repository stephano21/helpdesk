using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Helpdesk.Infrastructure.Services;

/// <summary>Normaliza las rúbricas manuscritas antes de guardarlas.</summary>
public interface ISignatureImageProcessor
{
    /// <summary>
    /// Recorta el lienzo vacío que rodea al trazo y limita el tamaño de la imagen.
    /// Si algo falla, devuelve la imagen original: perder la firma sería peor que guardarla sin recortar.
    /// </summary>
    byte[] Normalize(byte[] png);
}

public class SignatureImageProcessor(ILogger<SignatureImageProcessor> logger) : ISignatureImageProcessor
{
    /// <summary>Un píxel por debajo de este alfa se considera lienzo vacío, no trazo.</summary>
    private const byte InkThreshold = 8;

    /// <summary>Suficiente para imprimir nítido en el acta sin guardar imágenes enormes.</summary>
    private const int MaxWidth = 1400;
    private const int MaxHeight = 500;

    public byte[] Normalize(byte[] png)
    {
        try
        {
            using var original = SKBitmap.Decode(png);
            if (original is null) return png;

            var bounds = FindInkBounds(original);
            if (bounds.IsEmpty) return png;

            using var cropped = Crop(original, bounds);
            using var resized = Downscale(cropped);
            using var image = SKImage.FromBitmap(resized ?? cropped);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);

            return data.ToArray();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo recortar la firma; se guarda tal como llegó");
            return png;
        }
    }

    /// <summary>Rectángulo que ocupa el trazo, con un margen proporcional para que no quede pegado al borde.</summary>
    private static SKRectI FindInkBounds(SKBitmap bitmap)
    {
        int minX = bitmap.Width, minY = bitmap.Height, maxX = -1, maxY = -1;

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);

                // El lienzo llega transparente; un fondo blanco opaco también cuenta como vacío.
                var isBlank = pixel.Alpha <= InkThreshold ||
                              (pixel.Red > 245 && pixel.Green > 245 && pixel.Blue > 245);
                if (isBlank) continue;

                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        if (maxX < 0) return SKRectI.Empty;

        var padding = Math.Max(2, (int)(Math.Min(bitmap.Width, bitmap.Height) * 0.04));
        return new SKRectI(
            Math.Max(0, minX - padding),
            Math.Max(0, minY - padding),
            Math.Min(bitmap.Width, maxX + padding + 1),
            Math.Min(bitmap.Height, maxY + padding + 1));
    }

    private static SKBitmap Crop(SKBitmap source, SKRectI bounds)
    {
        var cropped = new SKBitmap(bounds.Width, bounds.Height);
        source.ExtractSubset(cropped, bounds);
        return cropped;
    }

    private static SKBitmap? Downscale(SKBitmap source)
    {
        var scale = Math.Min(
            (float)MaxWidth / source.Width,
            (float)MaxHeight / source.Height);

        if (scale >= 1f) return null;

        var width = Math.Max(1, (int)(source.Width * scale));
        var height = Math.Max(1, (int)(source.Height * scale));
        return source.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
    }
}
