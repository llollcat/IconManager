using System.Runtime.InteropServices;
using SkiaSharp;

namespace IconManager.Windows;

/// <summary>Одна иконка, извлечённая из исполняемого файла или библиотеки.</summary>
public sealed record ExtractedExecutableIcon(int Index, byte[] Png);

/// <summary>
/// Извлечение ресурсов-иконок из EXE/DLL через Win32 (PrivateExtractIcons/GetIconInfo/DrawIconEx)
/// и сохранение их в PNG. Используется для выбора иконки из exe и для подбора по папке.
/// </summary>
public static class ExecutableIconExtractor
{
    private const uint DiNormal = 0x0003;
    private const uint DibRgbColors = 0x0000;
    private const int MaxIcons = 64;

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public uint[] bmiColors;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PrivateExtractIconsW(
        string lpszFile,
        int nIconIndex,
        int cxIcon,
        int cyIcon,
        IntPtr[]? phicon,
        uint[]? piconid,
        uint nIcons,
        uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyWidth, uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr ho);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetObject(IntPtr h, int c, out BITMAP pv);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, byte[] lpvBits, ref BITMAPINFO lpbmi, uint usage);

    /// <summary>Количество иконок в файле (0, если файл не содержит иконок или недоступен).</summary>
    public static int GetIconCount(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return 0;
            }

            var count = (int)ExtractIconExW(path, -1, null, null, 0);
            return Math.Clamp(count, 0, MaxIcons);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Извлекает все иконки файла (до 64) в PNG 256×256.</summary>
    public static IReadOnlyList<ExtractedExecutableIcon> ExtractAll(string path, int max = MaxIcons)
    {
        var count = GetIconCount(path);
        var result = new List<ExtractedExecutableIcon>();
        for (var index = 0; index < Math.Min(count, Math.Min(max, MaxIcons)); index++)
        {
            var png = ExtractPng(path, index);
            if (png is not null)
            {
                result.Add(new ExtractedExecutableIcon(index, png));
            }
        }

        return result;
    }

    /// <summary>Извлекает одну иконку по индексу в PNG 256×256 (null, если ресурс недоступен).</summary>
    public static byte[]? ExtractPng(string path, int index)
    {
        if (string.IsNullOrWhiteSpace(path) || index < 0 || !File.Exists(path))
        {
            return null;
        }

        var handles = new IntPtr[1];
        var ids = new uint[1];
        uint extracted;
        try
        {
            extracted = PrivateExtractIconsW(path, index, 256, 256, handles, ids, 1, 0);
        }
        catch
        {
            return null;
        }

        if (extracted == 0 || handles[0] == IntPtr.Zero)
        {
            // Запасной путь для файлов, которые не отдаются PrivateExtractIcons.
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            try
            {
                if (ExtractIconExW(path, index, large, small, 1) == 0)
                {
                    return null;
                }
            }
            catch
            {
                return null;
            }

            var fallback = large[0] != IntPtr.Zero ? large[0] : small[0];
            try
            {
                var png = fallback != IntPtr.Zero ? RenderIconToPng(fallback) : null;
                if (large[0] != IntPtr.Zero)
                {
                    DestroyIcon(large[0]);
                }

                if (small[0] != IntPtr.Zero && small[0] != large[0])
                {
                    DestroyIcon(small[0]);
                }

                return png;
            }
            catch
            {
                if (large[0] != IntPtr.Zero)
                {
                    DestroyIcon(large[0]);
                }

                if (small[0] != IntPtr.Zero && small[0] != large[0])
                {
                    DestroyIcon(small[0]);
                }

                return null;
            }
        }

        try
        {
            return RenderIconToPng(handles[0]);
        }
        catch
        {
            return null;
        }
        finally
        {
            DestroyIcon(handles[0]);
        }
    }

    private static byte[]? RenderIconToPng(IntPtr hIcon)
    {
        if (!GetIconInfo(hIcon, out var info))
        {
            return null;
        }

        try
        {
            var width = 256;
            var height = 256;
            if (info.hbmColor != IntPtr.Zero && GetObject(info.hbmColor, Marshal.SizeOf<BITMAP>(), out var bitmap) != 0 && bitmap.bmWidth > 0 && bitmap.bmHeight > 0)
            {
                width = Math.Min(bitmap.bmWidth, 512);
                height = Math.Min(bitmap.bmHeight, 512);
            }

            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0,
                },
            };
            bmi.bmiColors = new uint[3];

            var hdc = CreateCompatibleDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero)
            {
                return null;
            }

            var hbmp = CreateDIBSection(hdc, ref bmi, DibRgbColors, out var bits, IntPtr.Zero, 0);
            if (hbmp == IntPtr.Zero || bits == IntPtr.Zero)
            {
                if (hbmp != IntPtr.Zero)
                {
                    DeleteObject(hbmp);
                }

                DeleteDC(hdc);
                return null;
            }

            var old = SelectObject(hdc, hbmp);
            try
            {
                var pixels = new byte[width * height * 4];
                Marshal.Copy(pixels, 0, bits, pixels.Length);
                DrawIconEx(hdc, 0, 0, hIcon, width, height, 0, IntPtr.Zero, DiNormal);
                Marshal.Copy(bits, pixels, 0, pixels.Length);

                var hasAlpha = false;
                for (var i = 3; i < pixels.Length; i += 4)
                {
                    if (pixels[i] != 0)
                    {
                        hasAlpha = true;
                        break;
                    }
                }

                if (!hasAlpha)
                {
                    ApplyMaskAlpha(pixels, width, height, info.hbmMask);
                }

                using var output = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
                Marshal.Copy(pixels, 0, output.GetPixels(), pixels.Length);
                using var image = SKImage.FromBitmap(output);
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                return data?.ToArray();
            }
            finally
            {
                SelectObject(hdc, old);
                DeleteObject(hbmp);
                DeleteDC(hdc);
            }
        }
        finally
        {
            if (info.hbmColor != IntPtr.Zero)
            {
                DeleteObject(info.hbmColor);
            }

            if (info.hbmMask != IntPtr.Zero)
            {
                DeleteObject(info.hbmMask);
            }
        }
    }

    /// <summary>Для старых иконок без альфа-канала прозрачность задаётся AND-маской.</summary>
    private static void ApplyMaskAlpha(byte[] pixels, int width, int height, IntPtr hbmMask)
    {
        if (hbmMask == IntPtr.Zero)
        {
            for (var i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
            }

            return;
        }

        var maskStride = ((width + 31) / 32) * 4;
        var mask = new byte[maskStride * height];
        var hdc = CreateCompatibleDC(IntPtr.Zero);
        if (hdc != IntPtr.Zero)
        {
            try
            {
                var bmi = new BITMAPINFO
                {
                    bmiHeader = new BITMAPINFOHEADER
                    {
                        biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                        biWidth = width,
                        biHeight = -height,
                        biPlanes = 1,
                        biBitCount = 1,
                        biCompression = 0,
                    },
                };
                bmi.bmiColors = new uint[3];
                var copied = GetDIBits(hdc, hbmMask, 0, (uint)height, mask, ref bmi, DibRgbColors);
                if (copied == 0)
                {
                    Array.Clear(mask);
                }
            }
            finally
            {
                DeleteDC(hdc);
            }
        }

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var bit = (mask[y * maskStride + (x >> 3)] >> (7 - (x & 7))) & 1;
                var offset = (y * width + x) * 4;
                if (bit != 0)
                {
                    pixels[offset] = 0;
                    pixels[offset + 1] = 0;
                    pixels[offset + 2] = 0;
                    pixels[offset + 3] = 0;
                }
                else
                {
                    pixels[offset + 3] = 255;
                }
            }
        }
    }
}
