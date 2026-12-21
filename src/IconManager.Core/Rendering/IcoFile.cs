using System.Buffers.Binary;

namespace IconManager.Core.Rendering;

public readonly record struct IcoImage(int Size, byte[] Data, bool IsPng);

/// <summary>Сборка и чтение многоразмерных .ico файлов.</summary>
public static class IcoFile
{
    public static IReadOnlyList<int> DefaultSizes { get; } = [16, 24, 32, 48, 64, 128, 256];

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Собирает ICO из набора изображений (PNG или DIB).</summary>
    public static byte[] Build(IReadOnlyList<IcoImage> images)
    {
        if (images.Count == 0)
        {
            throw new ArgumentException("Нужно хотя бы одно изображение для ICO.", nameof(images));
        }

        var ordered = images.OrderBy(i => i.Size).ToList();
        var headerSize = 6 + 16 * ordered.Count;
        var totalSize = headerSize + ordered.Sum(i => i.Data.Length);
        var result = new byte[totalSize];

        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(0, 2), 0); // reserved
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2, 2), 1); // type: icon
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(4, 2), (ushort)ordered.Count);

        var entryOffset = 6;
        var dataOffset = headerSize;

        foreach (var image in ordered)
        {
            var dimension = (byte)(image.Size >= 256 ? 0 : image.Size);
            result[entryOffset] = dimension;
            result[entryOffset + 1] = dimension;
            result[entryOffset + 2] = 0; // color count
            result[entryOffset + 3] = 0; // reserved
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(entryOffset + 4, 2), 1); // planes
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(entryOffset + 6, 2), 32); // bit count
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(entryOffset + 8, 4), (uint)image.Data.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(entryOffset + 12, 4), (uint)dataOffset);

            Buffer.BlockCopy(image.Data, 0, result, dataOffset, image.Data.Length);
            entryOffset += 16;
            dataOffset += image.Data.Length;
        }

        return result;
    }

    /// <summary>Возвращает список размеров (в пикселях) из заголовка ICO.</summary>
    public static IReadOnlyList<int> ReadSizes(byte[] ico)
    {
        if (!TryReadDirectory(ico, out var count, out _))
        {
            return Array.Empty<int>();
        }

        var sizes = new List<int>(count);
        for (var i = 0; i < count; i++)
        {
            var entryOffset = 6 + i * 16;
            var width = ico[entryOffset];
            sizes.Add(width == 0 ? 256 : width);
        }

        return sizes;
    }

    /// <summary>Извлекает PNG-данные наибольшего размера (обычно 256×256) для предпросмотра.</summary>
    public static bool TryGetLargestPng(byte[] ico, out byte[] png)
    {
        png = Array.Empty<byte>();
        if (!TryReadDirectory(ico, out var count, out _))
        {
            return false;
        }

        byte[]? best = null;
        var bestSize = 0;
        for (var i = 0; i < count; i++)
        {
            var entryOffset = 6 + i * 16;
            var width = ico[entryOffset];
            var size = width == 0 ? 256 : width;
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entryOffset + 8, 4));
            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entryOffset + 12, 4));

            if (length <= 8 || offset < 0 || offset + length > ico.Length)
            {
                continue;
            }

            if (ico.AsSpan(offset, 8).SequenceEqual(PngSignature) && size >= bestSize)
            {
                bestSize = size;
                best = ico.AsSpan(offset, length).ToArray();
            }
        }

        if (best is null)
        {
            return false;
        }

        png = best;
        return true;
    }

    /// <summary>Проверяет, что данные являются корректным ICO-контейнером.</summary>
    public static bool IsValid(byte[] ico) => TryReadDirectory(ico, out _, out _);

    private static bool TryReadDirectory(byte[] ico, out int count, out int headerSize)
    {
        count = 0;
        headerSize = 0;
        if (ico is null || ico.Length < 6)
        {
            return false;
        }

        var reserved = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0, 2));
        var type = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2, 2));
        count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4, 2));
        headerSize = 6 + count * 16;

        return reserved == 0 && type == 1 && count > 0 && headerSize <= ico.Length;
    }
}
