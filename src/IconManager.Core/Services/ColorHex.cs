using System.Globalization;
using System.Text.RegularExpressions;

namespace IconManager.Core.Services;

/// <summary>Работа с цветами в формате RRGGBB.</summary>
public static partial class ColorHex
{
    public const string Default = "3B82F6";

    /// <summary>Пресеты цветов для выбора в интерфейсе.</summary>
    public static IReadOnlyList<string> Palette { get; } =
    [
        "3B82F6", // blue
        "6366F1", // indigo
        "8B5CF6", // violet
        "EC4899", // pink
        "F43F5E", // rose
        "EF4444", // red
        "F97316", // orange
        "F59E0B", // amber
        "EAB308", // yellow
        "84CC16", // lime
        "22C55E", // green
        "10B981", // emerald
        "14B8A6", // teal
        "06B6D4", // cyan
        "0EA5E9", // sky
        "64748B", // slate
        "334155", // slate dark
        "92400E", // brown
    ];

    [GeneratedRegex("^[0-9A-Fa-f]{6}$")]
    private static partial Regex RgbRegex();

    /// <summary>Приводит цвет к виду RRGGBB (верхний регистр, без '#'). Некорректное значение заменяется на синий.</summary>
    public static string Normalize(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Default;
        }

        var value = hex.Trim().TrimStart('#').ToUpperInvariant();

        if (value.Length == 3 && value.All(Uri.IsHexDigit))
        {
            value = string.Concat(value.Select(c => new string(c, 2)));
        }

        if (value.Length == 8 && value.All(Uri.IsHexDigit))
        {
            // Формат AARRGGBB — отбрасываем альфу.
            value = value[2..];
        }

        return RgbRegex().IsMatch(value) ? value : Default;
    }

    public static bool IsValid(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var value = hex.Trim().TrimStart('#');
        return RgbRegex().IsMatch(value);
    }

    /// <summary>Яркость 0..1 (для выбора контрастного текста).</summary>
    public static double GetLuminance(string hex)
    {
        var value = Normalize(hex);
        var r = int.Parse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var g = int.Parse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var b = int.Parse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }

    public static (byte R, byte G, byte B) ToRgb(string hex)
    {
        var value = Normalize(hex);
        return (
            byte.Parse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }
}
