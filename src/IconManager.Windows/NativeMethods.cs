using System.Runtime.InteropServices;
using System.Text;

namespace IconManager.Windows;

internal static class NativeMethods
{
    public const int SHCNE_UPDATEDIR = 0x00001000;
    public const int SHCNE_UPDATEITEM = 0x00002000;
    public const int SHCNE_UPDATEIMAGE = 0x00008000;
    public const int SHCNE_ASSOCCHANGED = 0x08000000;
    public const uint SHCNF_IDLIST = 0x0000;
    public const uint SHCNF_PATHW = 0x0005;
    public const uint SHCNF_FLUSH = 0x1000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WritePrivateProfileStringW(string? lpAppName, string? lpKeyName, string? lpString, string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    public static extern uint GetPrivateProfileStringW(
        string? lpAppName,
        string? lpKeyName,
        string lpDefault,
        StringBuilder lpReturnedString,
        uint nSize,
        string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    public static extern uint GetPrivateProfileSectionNamesW(
        StringBuilder lpReturnedString,
        uint nSize,
        string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    public static extern uint GetPrivateProfileSectionW(
        string lpAppName,
        StringBuilder lpReturnedString,
        uint nSize,
        string lpFileName);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    public static extern int MultiByteToWideChar(
        uint codePage,
        uint dwFlags,
        byte[] lpMultiByteStr,
        int cbMultiByte,
        [Out] char[]? lpWideCharStr,
        int cchWideChar);

    // Экспорт в shell32.dll называется просто SHChangeNotify (без суффикса A/W).
    [DllImport("shell32.dll", EntryPoint = "SHChangeNotify", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern void SHChangeNotifyPath(int wEventId, uint uFlags, string dwItem1, IntPtr dwItem2);

    [DllImport("shell32.dll", EntryPoint = "SHChangeNotify", ExactSpelling = true)]
    public static extern void SHChangeNotifyIdList(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public static void NotifyDirectoryUpdated(string folderPath)
    {
        SHChangeNotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSH, folderPath, IntPtr.Zero);
    }

    /// <summary>
    /// Уведомляет оболочку об изменении иконки самой папки (desktop.ini):
    /// SHCNE_UPDATEITEM обновляет элемент папки, SHCNE_UPDATEDIR — её содержимое и список в родительской папке.
    /// Одного SHCNE_UPDATEDIR недостаточно: после первого применения Проводник перестаёт перечитывать иконку папки.
    /// </summary>
    public static void NotifyFolderIconChanged(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        var full = folderPath.Trim();
        try
        {
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (full.Length == 2 && char.IsAsciiLetter(full[0]) && full[1] == ':')
            {
                full += Path.DirectorySeparatorChar;
            }

            SHChangeNotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, full, IntPtr.Zero);
            SHChangeNotifyPath(SHCNE_UPDATEIMAGE, SHCNF_PATHW | SHCNF_FLUSH, full, IntPtr.Zero);
            SHChangeNotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSH, full, IntPtr.Zero);

            var parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent) &&
                !string.Equals(parent, full, StringComparison.OrdinalIgnoreCase))
            {
                SHChangeNotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSH, parent, IntPtr.Zero);
            }
        }
        catch
        {
            // Уведомление оболочки не должно мешать применению иконки.
        }
    }

    public static void NotifyFileUpdated(string filePath)
    {
        SHChangeNotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, filePath, IntPtr.Zero);
    }

    public static void NotifyAssociationsChanged()
    {
        SHChangeNotifyIdList(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
    }
}
