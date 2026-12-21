using System.Buffers.Binary;
using IconManager.BundledIcons;
using IconManager.Core.Models;
using IconManager.Core.Rendering;
using SkiaSharp;
using Xunit;

namespace IconManager.Tests;

public class IcoFileTests
{
    private static byte[] FakeImage(int size, bool png, byte fill)
    {
        var data = new byte[32 + (size % 7)];
        Array.Fill(data, fill);
        if (png)
        {
            byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
            signature.CopyTo(data, 0);
        }

        return data;
    }

    [Fact]
    public void DefaultSizes_содержат_ожидаемый_набор() =>
        Assert.Equal([16, 24, 32, 48, 64, 128, 256], IcoFile.DefaultSizes);

    [Fact]
    public void Build_собирает_корректный_заголовок_и_сортирует_по_размеру()
    {
        var small = FakeImage(16, png: false, 0x11);
        var large = FakeImage(256, png: true, 0x22);
        var mid = FakeImage(32, png: false, 0x33);
        var ico = IcoFile.Build(
        [
            new IcoImage(256, large, true),
            new IcoImage(16, small, false),
            new IcoImage(32, mid, false),
        ]);

        Assert.True(IcoFile.IsValid(ico));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0, 2)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2, 2)));
        Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4, 2)));
        Assert.Equal([16, 32, 256], IcoFile.ReadSizes(ico));

        // Запись 256 кодируется нулём в байте ширины и высоты.
        Assert.Equal(0, ico[6 + 2 * 16]);
        Assert.Equal(0, ico[6 + 2 * 16 + 1]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(6 + 4, 2)));
        Assert.Equal(32, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(6 + 6, 2)));

        var offset = 6 + 16 * 3;
        foreach (var (index, data, size) in new[] { (0, small, 16), (1, mid, 32), (2, large, 256) })
        {
            var entry = 6 + index * 16;
            Assert.Equal(size >= 256 ? 0 : size, ico[entry]);
            Assert.Equal(data.Length, (int)BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entry + 8, 4)));
            Assert.Equal(offset, (int)BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entry + 12, 4)));
            Assert.Equal(data, ico.AsSpan(offset, data.Length).ToArray());
            offset += data.Length;
        }

        Assert.Equal(offset, ico.Length);
    }

    [Fact]
    public void Build_без_изображений_бросает_исключение() =>
        Assert.Throws<ArgumentException>(() => IcoFile.Build([]));

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0, 0, 1, 0 })]
    [InlineData(new byte[] { 1, 0, 1, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0, 0, 2, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0, 0, 1, 0, 0, 0 })]
    public void Некорректные_данные_не_считаются_ICO(byte[] data)
    {
        Assert.False(IcoFile.IsValid(data));
        Assert.Empty(IcoFile.ReadSizes(data));
        Assert.False(IcoFile.TryGetLargestPng(data, out _));
    }

    [Fact]
    public void TryGetLargestPng_возвращает_наибольший_PNG()
    {
        var png64 = FakeImage(64, png: true, 0x44);
        var png256 = FakeImage(256, png: true, 0x22);
        var ico = IcoFile.Build(
        [
            new IcoImage(16, FakeImage(16, png: false, 0x11), false),
            new IcoImage(64, png64, true),
            new IcoImage(256, png256, true),
        ]);

        Assert.True(IcoFile.TryGetLargestPng(ico, out var png));
        Assert.Equal(png256, png);
    }

    [Fact]
    public void TryGetLargestPng_без_PNG_возвращает_false()
    {
        var ico = IcoFile.Build([new IcoImage(32, FakeImage(32, png: false, 0x33), false)]);
        Assert.False(IcoFile.TryGetLargestPng(ico, out var png));
        Assert.Empty(png);
    }
}

public class SvgIconRendererTests
{
    private const string SimpleSquareSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><rect x=\"2\" y=\"2\" width=\"20\" height=\"20\" fill=\"currentColor\"/></svg>";

    [Fact]
    public void PrepareSvg_убирает_BOM_и_заменяет_currentColor()
    {
        var svg = "\uFEFF  <svg fill=\"currentColor\"><path stroke=\"CURRENTCOLOR\"/></svg>  ";
        var result = SvgIconRenderer.PrepareSvg(svg);
        Assert.Equal("<svg fill=\"#000000\"><path stroke=\"#000000\"/></svg>", result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\uFEFF")]
    public void PrepareSvg_пустой_SVG_бросает_исключение(string svg) =>
        Assert.Throws<InvalidOperationException>(() => SvgIconRenderer.PrepareSvg(svg));

    [Fact]
    public void RenderPng_глиф_рисует_цветной_глиф_на_прозрачном_фоне()
    {
        var png = SvgIconRenderer.RenderPng(SimpleSquareSvg, IconStyle.Glyph, "FF0000", 64);
        using var bitmap = SKBitmap.Decode(png);

        Assert.NotNull(bitmap);
        Assert.Equal(64, bitmap.Width);
        Assert.Equal(64, bitmap.Height);

        var center = bitmap.GetPixel(32, 32);
        Assert.Equal(new SKColor(255, 0, 0, 255), center);
        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void RenderPng_плитка_рисует_белый_глиф_на_цветной_подложке()
    {
        var png = SvgIconRenderer.RenderPng(SimpleSquareSvg, IconStyle.Tile, "3B82F6", 64);
        using var bitmap = SKBitmap.Decode(png);

        Assert.NotNull(bitmap);
        var center = bitmap.GetPixel(32, 32);
        Assert.Equal(new SKColor(255, 255, 255, 255), center);

        // Точка внутри подложки левее глифа (глиф занимает центральные 56%).
        var tile = bitmap.GetPixel(8, 32);
        Assert.Equal(255, tile.Alpha);
        Assert.Equal(0x3B, tile.Red);
        Assert.Equal(0x82, tile.Green);
        Assert.Equal(0xF6, tile.Blue);

        // Угол скруглённой плитки прозрачен.
        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void RenderPng_плитка_на_светлом_фоне_использует_тёмный_глиф()
    {
        var png = SvgIconRenderer.RenderPng(SimpleSquareSvg, IconStyle.Tile, "FAFAFA", 64);
        using var bitmap = SKBitmap.Decode(png);

        Assert.NotNull(bitmap);
        var center = bitmap.GetPixel(32, 32);
        Assert.Equal(0xFF, center.Alpha);
        Assert.Equal(new SKColor(0x1F, 0x29, 0x37, 255), center);

        var tile = bitmap.GetPixel(8, 32);
        Assert.Equal(new SKColor(0xFA, 0xFA, 0xFA, 255), tile);
    }

    [Fact]
    public void RenderPng_некорректный_размер_бросает_исключение()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SvgIconRenderer.RenderPng(SimpleSquareSvg, IconStyle.Glyph, "FF0000", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SvgIconRenderer.RenderPng(SimpleSquareSvg, IconStyle.Glyph, "FF0000", 2000));
    }

    [Fact]
    public void RenderIco_создаёт_DIB_для_малых_размеров_и_PNG_для_256()
    {
        var ico = SvgIconRenderer.RenderIco(SimpleSquareSvg, IconStyle.Glyph, "00AA00", [16, 32, 256]);

        Assert.True(IcoFile.IsValid(ico));
        Assert.Equal([16, 32, 256], IcoFile.ReadSizes(ico));

        // 16×16: DIB (BITMAPINFOHEADER), а не PNG.
        var length16 = (int)BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(6 + 8, 4));
        var offset16 = (int)BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(6 + 12, 4));
        Assert.Equal(40, BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(offset16, 4)));
        Assert.Equal(16, BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(offset16 + 4, 4)));
        Assert.Equal(32, BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(offset16 + 8, 4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(ico.AsSpan(offset16 + 12, 2)));
        Assert.Equal(32, BinaryPrimitives.ReadInt16LittleEndian(ico.AsSpan(offset16 + 14, 2)));
        Assert.Equal(40 + 16 * 16 * 4 + 4 * 16, length16);

        // Пиксели DIB хранятся снизу вверх в формате BGRA; в центре — непрозрачный зелёный глиф.
        const int rowBytes = 16 * 4;
        var centerPixel = offset16 + 40 + (15 - 8) * rowBytes + 8 * 4;
        Assert.Equal(0, ico[centerPixel]);       // B
        Assert.Equal(0xAA, ico[centerPixel + 1]); // G
        Assert.Equal(0, ico[centerPixel + 2]);    // R
        Assert.Equal(255, ico[centerPixel + 3]);  // A

        // Верхний левый пиксель (в DIB — последняя строка) прозрачен.
        var cornerPixel = offset16 + 40 + 15 * rowBytes;
        Assert.Equal(0, ico[cornerPixel + 3]);

        // 256×256: PNG.
        Assert.True(IcoFile.TryGetLargestPng(ico, out var png));
        using var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(256, bitmap.Width);
        Assert.Equal(256, bitmap.Height);
    }

    [Fact]
    public void RenderIco_по_умолчанию_использует_все_стандартные_размеры()
    {
        var ico = SvgIconRenderer.RenderIco(SimpleSquareSvg, IconStyle.Tile, "3B82F6");
        Assert.Equal(IcoFile.DefaultSizes, IcoFile.ReadSizes(ico));
    }

    [Fact]
    public void RenderIco_игнорирует_дубликаты_размеров()
    {
        var ico = SvgIconRenderer.RenderIco(SimpleSquareSvg, IconStyle.Glyph, "FF0000", [32, 16, 32]);
        Assert.Equal([16, 32], IcoFile.ReadSizes(ico));
    }

    [Fact]
    public void Встроенные_Lucide_SVG_рендерятся()
    {
        var svg = BundledIconsCatalog.GetSvg("music");
        Assert.NotNull(svg);
        var png = SvgIconRenderer.RenderPng(svg!, IconStyle.Glyph, "8B5CF6", 32);
        using var bitmap = SKBitmap.Decode(png);

        Assert.NotNull(bitmap);
        var opaque = 0;
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha > 0)
                {
                    opaque++;
                }
            }
        }

        Assert.True(opaque > 10, "Глиф должен содержать непрозрачные пиксели.");
    }
}

public class RasterIconRendererTests
{
    private const string SquareSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24">
          <rect x="4" y="4" width="16" height="16" fill="#00AA00"/>
        </svg>
        """;

    [Fact]
    public void BuildIco_из_PNG_создаёт_многоразмерный_ICO()
    {
        var png = SvgIconRenderer.RenderPng(SquareSvg, IconStyle.Tile, "00AA00", 128);

        var ico = RasterIconRenderer.BuildIco(png);

        Assert.True(IcoFile.IsValid(ico));
        Assert.Equal(IcoFile.DefaultSizes, IcoFile.ReadSizes(ico));
        Assert.True(IcoFile.TryGetLargestPng(ico, out var preview));
        using var bitmap = SKBitmap.Decode(preview);
        Assert.NotNull(bitmap);
        Assert.Equal(256, bitmap.Width);
        Assert.Equal(256, bitmap.Height);
    }

    [Fact]
    public void BuildIco_поддерживает_неквадратное_изображение_и_свой_набор_размеров()
    {
        using var wide = new SKBitmap(80, 40);
        using (var canvas = new SKCanvas(wide))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = new SKColor(0x00, 0xAA, 0x00) };
            canvas.DrawRect(20, 10, 40, 20, paint);
        }

        var ico = RasterIconRenderer.BuildIco(wide, [16, 32, 48]);

        Assert.Equal([16, 32, 48], IcoFile.ReadSizes(ico));
        Assert.False(IcoFile.TryGetLargestPng(ico, out _));
    }

    [Fact]
    public void TryGetPreviewPng_извлекает_PNG_из_ICO_и_декодирует_PNG()
    {
        var png = SvgIconRenderer.RenderPng(SquareSvg, IconStyle.Glyph, "00AA00", 64);
        var ico = SvgIconRenderer.RenderIco(SquareSvg, IconStyle.Glyph, "00AA00", [16, 256]);

        var fromIco = RasterIconRenderer.TryGetPreviewPng(ico);
        Assert.NotNull(fromIco);
        using (var bitmap = SKBitmap.Decode(fromIco))
        {
            Assert.NotNull(bitmap);
            Assert.Equal(256, bitmap.Width);
        }

        var fromPng = RasterIconRenderer.TryGetPreviewPng(png);
        Assert.NotNull(fromPng);
        using (var bitmap = SKBitmap.Decode(fromPng))
        {
            Assert.NotNull(bitmap);
            Assert.Equal(64, bitmap.Width);
        }

        Assert.Null(RasterIconRenderer.TryGetPreviewPng([]));
        Assert.Null(RasterIconRenderer.TryGetPreviewPng([1, 2, 3, 4, 5]));
    }

    [Fact]
    public void BuildIco_некорректные_данные_бросает_исключение()
    {
        Assert.Throws<InvalidDataException>(() => RasterIconRenderer.BuildIco([1, 2, 3, 4]));
    }
}
