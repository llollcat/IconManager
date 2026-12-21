using Microsoft.UI.Xaml.Media.Imaging;

namespace IconManager.App.Models;

/// <summary>Иконка, извлечённая из EXE/DLL, для показа в диалоге выбора.</summary>
public sealed record ExecutableIconChoice(int Index, byte[] Png, BitmapImage? Preview, string Label);
