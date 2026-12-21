using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using IconManager.Core.Models;
using IconManager.Core.Services;
using SkiaSharp;
using Svg.Skia;

namespace IconManager.Core.Rendering;

/// <summary>
/// Рендер монохромных SVG (Simple Icons, Lucide) в PNG и многоразмерные .ico.
/// Поддерживает два варианта: цветной глиф на прозрачном фоне и белый глиф на цветной скруглённой подложке.
/// </summary>
public static partial class SvgIconRenderer
{
    [GeneratedRegex("currentColor", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CurrentColorRegex();

    /// <summary>Готовит SVG к разбору: убирает BOM и заменяет currentColor на конкретный цвет.</summary>
    public static string PrepareSvg(string svgContent)
    {
        var text = (svgContent ?? string.Empty).TrimStart('\uFEFF').Trim();
        if (text.Length == 0)
        {
            throw new InvalidOperationException("Пустой SVG.");
        }

        return CurrentColorRegex().Replace(text, "#000000");
    }

    /// <summary>Рендерит PNG заданного размера.</summary>
    public static byte[] RenderPng(string svgContent, IconStyle style, string colorHex, int size)
    {
        if (size is < 1 or > 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        using var svg = LoadSvg(svgContent);
        return RenderPngCore(svg, style, colorHex, size);
    }

    /// <summary>Рендерит многоразмерный .ico: DIB для размеров &lt; 256 и PNG для 256.</summary>
    public static byte[] RenderIco(string svgContent, IconStyle style, string colorHex, IReadOnlyList<int>? sizes = null)
    {
        using var svg = LoadSvg(svgContent);
        var targetSizes = sizes ?? IcoFile.DefaultSizes;
        var images = new List<IcoImage>(targetSizes.Count);

        foreach (var size in targetSizes.Distinct().OrderBy(s => s))
        {
            if (size >= 256)
            {
                images.Add(new IcoImage(256, RenderPngCore(svg, style, colorHex, 256), IsPng: true));
            }
            else
            {
                images.Add(new IcoImage(size, RenderDibCore(svg, style, colorHex, size), IsPng: false));
            }
        }

        return IcoFile.Build(images);
    }

    private static SKSvg LoadSvg(string svgContent)
    {
        var prepared = PrepareSvg(svgContent);
        var svg = new SKSvg();
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(prepared));
            svg.Load(stream);
            if (svg.Picture is null)
            {
                throw new InvalidOperationException("Не удалось разобрать SVG: отсутствует изображение.");
            }

            return svg;
        }
        catch
        {
            svg.Dispose();
            throw;
        }
    }

    private static byte[] RenderPngCore(SKSvg svg, IconStyle style, string colorHex, int size)
    {
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException("Не удалось создать поверхность Skia.");
        Draw(surface.Canvas, svg, style, colorHex, size);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] RenderDibCore(SKSvg svg, IconStyle style, string colorHex, int size)
    {
        var info = new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException("Не удалось создать поверхность Skia.");
        Draw(surface.Canvas, svg, style, colorHex, size);
        using var image = surface.Snapshot();

        var pixels = new byte[size * size * 4];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            if (!image.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0))
            {
                throw new InvalidOperationException("Не удалось прочитать пиксели изображения.");
            }
        }
        finally
        {
            handle.Free();
        }

        // Premultiplied BGRA → straight BGRA
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            if (alpha == 0)
            {
                pixels[i] = 0;
                pixels[i + 1] = 0;
                pixels[i + 2] = 0;
            }
            else if (alpha < 255)
            {
                pixels[i] = (byte)Math.Min(255, (pixels[i] * 255 + alpha / 2) / alpha);
                pixels[i + 1] = (byte)Math.Min(255, (pixels[i + 1] * 255 + alpha / 2) / alpha);
                pixels[i + 2] = (byte)Math.Min(255, (pixels[i + 2] * 255 + alpha / 2) / alpha);
            }
        }

        return BuildIconDib(size, pixels);
    }

    /// <summary>Формирует 32-битный DIB для ICO: BITMAPINFOHEADER + XOR (BGRA снизу вверх) + AND-маска.</summary>
    internal static byte[] BuildIconDib(int size, byte[] straightBgra)
    {
        var xorSize = size * size * 4;
        var andRowSize = ((size + 31) / 32) * 4;
        var andSize = andRowSize * size;
        var result = new byte[40 + xorSize + andSize];

        // BITMAPINFOHEADER
        WriteInt32(result, 0, 40);
        WriteInt32(result, 4, size);
        WriteInt32(result, 8, size * 2); // XOR + AND
        WriteInt16(result, 12, 1);
        WriteInt16(result, 14, 32);
        WriteInt32(result, 16, 0); // BI_RGB
        WriteInt32(result, 20, xorSize + andSize);
        // remaining fields (resolution, colors) = 0

        var rowBytes = size * 4;
        for (var y = 0; y < size; y++)
        {
            var sourceRow = size - 1 - y; // снизу вверх
            Buffer.BlockCopy(straightBgra, sourceRow * rowBytes, result, 40 + y * rowBytes, rowBytes);
        }

        // AND-маска остаётся нулевой: прозрачность задаётся альфа-каналом.
        return result;
    }

    private static void WriteInt32(byte[] buffer, int offset, int value) =>
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset, 4), value);

    private static void WriteInt16(byte[] buffer, int offset, short value) =>
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(offset, 2), value);

    private static void Draw(SKCanvas canvas, SKSvg svg, IconStyle style, string colorHex, int size)
    {
        var picture = svg.Picture ?? throw new InvalidOperationException("SVG не содержит изображения.");
        canvas.Clear(SKColors.Transparent);

        var color = ParseColor(colorHex);
        var bounds = picture.CullRect;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            bounds = new SKRect(0, 0, 24, 24);
        }

        float canvasSize = size;
        float inset;
        SKColor glyphColor;

        if (style == IconStyle.Tile)
        {
            var margin = canvasSize * 0.03f;
            var radius = canvasSize * 0.22f;
            using var backgroundPaint = new SKPaint
            {
                Color = color,
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
            };
            canvas.DrawRoundRect(new SKRect(margin, margin, canvasSize - margin, canvasSize - margin), radius, radius, backgroundPaint);

            inset = canvasSize * 0.22f;

            // На светлых фирменных цветах (жёлтый, лайм, почти белый) белый глиф не виден —
            // выбираем цвет глифа по контрасту с подложкой.
            glyphColor = GetRelativeLuminance(color) > 0.3
                ? new SKColor(0x1F, 0x29, 0x37)
                : SKColors.White;
        }
        else
        {
            inset = canvasSize * 0.07f;
            glyphColor = color;
        }

        var target = canvasSize - inset * 2;
        var scale = Math.Min(target / bounds.Width, target / bounds.Height);
        var translateX = inset + (target - bounds.Width * scale) / 2f - bounds.Left * scale;
        var translateY = inset + (target - bounds.Height * scale) / 2f - bounds.Top * scale;

        canvas.Save();
        canvas.Translate(translateX, translateY);
        canvas.Scale(scale);
        using var glyphPaint = new SKPaint
        {
            ColorFilter = SKColorFilter.CreateBlendMode(glyphColor, SKBlendMode.SrcIn),
            IsAntialias = true,
        };
        canvas.DrawPicture(picture, glyphPaint);
        canvas.Restore();
    }

    private static SKColor ParseColor(string hex)
    {
        var (r, g, b) = ColorHex.ToRgb(hex);
        return new SKColor(r, g, b, 255);
    }

    /// <summary>Относительная яркость по WCAG (0 — чёрный, 1 — белый).</summary>
    private static double GetRelativeLuminance(SKColor color) =>
        0.2126 * Linearize(color.Red / 255.0) +
        0.7152 * Linearize(color.Green / 255.0) +
        0.0722 * Linearize(color.Blue / 255.0);

    private static double Linearize(double channel) =>
        channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
}
