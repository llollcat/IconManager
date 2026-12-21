using IconManager.BundledIcons;
using IconManager.Core.Models;
using IconManager.Core.Rendering;
using IconManager.Core.Services;
using Xunit;

namespace IconManager.Tests;

public class BundledIconsTests
{
    [Fact]
    public void Набор_содержит_96_уникальных_иконок_с_корректными_метаданными()
    {
        var icons = BundledIconsCatalog.Icons;

        Assert.Equal(96, icons.Count);
        Assert.Equal(icons.Count, icons.Select(i => i.Slug).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var icon in icons)
        {
            Assert.Equal(IconSources.Bundled, icon.Source);
            Assert.Equal($"lu:{icon.Slug}", icon.Key);
            Assert.False(string.IsNullOrWhiteSpace(icon.Title));
            Assert.True(ColorHex.IsValid(icon.Hex), $"Некорректный цвет {icon.Hex} у иконки {icon.Slug}");
            Assert.Equal(ColorHex.Normalize(icon.Hex), icon.Hex);
            Assert.NotEmpty(icon.Keywords);
            Assert.Null(icon.SourceUrl);
            Assert.True(BundledIconsCatalog.Contains(icon.Slug), $"Нет SVG для {icon.Slug}");
        }
    }

    [Theory]
    [InlineData("folder")]
    [InlineData("folder-open")]
    [InlineData("folder-git-2")]
    [InlineData("files")]
    [InlineData("file-text")]
    [InlineData("file-spreadsheet")]
    [InlineData("music")]
    [InlineData("image")]
    [InlineData("film")]
    [InlineData("gamepad-2")]
    [InlineData("briefcase")]
    [InlineData("graduation-cap")]
    [InlineData("download")]
    [InlineData("archive")]
    [InlineData("code-xml")]
    [InlineData("cloud")]
    [InlineData("mail")]
    [InlineData("settings")]
    [InlineData("terminal")]
    [InlineData("database")]
    public void Ключевые_встроенные_иконки_присутствуют(string slug)
    {
        Assert.Contains(BundledIconsCatalog.Icons, i => i.Slug == slug);
        Assert.True(BundledIconsCatalog.Contains(slug));
    }

    [Fact]
    public void GetSvg_возвращает_исходный_SVG_без_учёта_регистра_и_null_для_неизвестных()
    {
        var svg = BundledIconsCatalog.GetSvg("folder");
        Assert.NotNull(svg);
        Assert.Contains("<svg", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("currentColor", svg, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(svg, BundledIconsCatalog.GetSvg("FOLDER"));
        Assert.Equal(svg, BundledIconsCatalog.GetSvg("  folder  "));
        Assert.Null(BundledIconsCatalog.GetSvg("no-such-icon"));
        Assert.Null(BundledIconsCatalog.GetSvg(""));
        Assert.Null(BundledIconsCatalog.GetSvg(null!));

        Assert.True(BundledIconsCatalog.Contains("Music"));
        Assert.False(BundledIconsCatalog.Contains("no-such-icon"));
        Assert.False(BundledIconsCatalog.Contains(""));
        Assert.False(BundledIconsCatalog.Contains(null!));
    }

    [Fact]
    public void Все_96_SVG_успешно_рендерятся_в_PNG()
    {
        foreach (var icon in BundledIconsCatalog.Icons)
        {
            var svg = BundledIconsCatalog.GetSvg(icon.Slug);
            Assert.NotNull(svg);

            var png = SvgIconRenderer.RenderPng(svg!, IconStyle.Glyph, icon.Hex, 24);
            Assert.True(png.Length > 8, $"PNG для {icon.Slug} пуст.");
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Take(4).ToArray());
        }
    }
}
