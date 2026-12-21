using System.Runtime.InteropServices;
using SkiaSharp;

namespace IconManager.Core.Rendering;

/// <summary>
/// Преобразование готовых изображений (PNG/JPG/BMP/ICO) в многоразмерные .ico
/// и подготовка PNG-предпросмотров. Используется при импорте своих иконок и иконок из EXE.
/// </summary>
public static class RasterIconRenderer
{
    /// <summary>
    /// Возвращает PNG для предпросмотра: из PNG-записи ICO или декодированием изображения.
    /// </summary>
    public static byte[]? TryGetPreviewPng(byte[] imageBytes)
    {
        if (imageBytes.Length == 0)
        {
            return null;
        }

        if (IcoFile.IsValid(imageBytes) && IcoFile.TryGetLargestPng(imageBytes, out var png))
        {
            return png;
        }

        try
        {
            using var bitmap = SKBitmap.Decode(imageBytes);
            if (bitmap is null)
            {
                return null;
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data?.ToArray();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Строит многоразмерный .ico из PNG/JPG/BMP (при необходимости масштабирует).</summary>
    public static byte[] BuildIco(byte[] imageBytes, IReadOnlyList<int>? sizes = null)
    {
        using var source = DecodeLargest(imageBytes);
        return BuildIco(source, sizes);
    }

    /// <summary>Строит многоразмерный .ico из растрового изображения.</summary>
    public static byte[] BuildIco(SKBitmap source, IReadOnlyList<int>? sizes = null)
    {
        if (source.Width <= 0 || source.Height <= 0)
        {
            throw new InvalidDataException("Некорректное изображение иконки.");
        }

        var targetSizes = sizes ?? IcoFile.DefaultSizes;
        var images = new List<IcoImage>(targetSizes.Count);
        foreach (var size in targetSizes.Distinct().OrderBy(s => s))
        {
            using var scaled = Scale(source, size);
            if (size >= 256)
            {
                using var image = SKImage.FromBitmap(scaled);
                using var data = image.Encode(SKEncodedImageFormat.Png, 100)
                    ?? throw new InvalidOperationException("Не удалось закодировать PNG.");
                images.Add(new IcoImage(256, data.ToArray(), IsPng: true));
            }
            else
            {
                images.Add(new IcoImage(size, BuildDib(scaled, size), IsPng: false));
            }
        }

        return IcoFile.Build(images);
    }

    /// <summary>Масштабирует изображение в квадрат size×size с сохранением пропорций.</summary>
    public static SKBitmap Scale(SKBitmap source, int size)
    {
        var target = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);

        var scale = Math.Min((float)size / source.Width, (float)size / source.Height);
        var width = Math.Max(1f, source.Width * scale);
        var height = Math.Max(1f, source.Height * scale);
        var left = (size - width) / 2f;
        var top = (size - height) / 2f;

        using var image = SKImage.FromBitmap(source);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.DrawImage(
            image,
            new SKRect(left, top, left + width, top + height),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
            paint);

        return target;
    }

    private static SKBitmap DecodeLargest(byte[] imageBytes)
    {
        try
        {
            if (IcoFile.IsValid(imageBytes) && IcoFile.TryGetLargestPng(imageBytes, out var png))
            {
                return SKBitmap.Decode(png) ?? throw new InvalidDataException("Не удалось декодировать PNG из ICO.");
            }

            return SKBitmap.Decode(imageBytes) ?? throw new InvalidDataException("Не удалось декодировать изображение.");
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException("Не удалось декодировать изображение: " + ex.Message, ex);
        }
    }

    private static byte[] BuildDib(SKBitmap scaled, int size)
    {
        using var straight = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(straight))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(scaled, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
        }

        var pixels = new byte[size * size * 4];
        Marshal.Copy(straight.GetPixels(), pixels, 0, pixels.Length);

        return SvgIconRenderer.BuildIconDib(size, pixels);
    }
}
