using IconManager.Core.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace IconManager.App.Services;

/// <summary>Вспомогательные методы для работы с изображениями и цветами в UI.</summary>
public static class BitmapHelper
{
    /// <summary>Создаёт BitmapImage из байтов PNG (или другого поддерживаемого формата).</summary>
    public static async Task<BitmapImage?> FromBytesAsync(byte[] bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        try
        {
            var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }

            stream.Seek(0);
            var image = new BitmapImage();
            await image.SetSourceAsync(stream);
            return image;
        }
        catch
        {
            return null;
        }
    }

    public static global::Windows.UI.Color ToColor(string hex)
    {
        var (r, g, b) = ColorHex.ToRgb(hex);
        return global::Windows.UI.Color.FromArgb(255, r, g, b);
    }

    public static SolidColorBrush ToBrush(string hex) => new(ToColor(hex));
}
