using System.Runtime.InteropServices;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace IconManager.App.Services;

/// <summary>Выбор папок через системный диалог (с корректной привязкой к окну приложения).</summary>
public static class FolderPickerHelper
{
    private const uint FosNoChangeDir = 0x00000008;
    private const uint FosPickFolders = 0x00000020;
    private const uint FosForceFileSystem = 0x00000040;
    private const uint FosAllowMultiSelect = 0x00000200;
    private const uint FosPathMustExist = 0x00000800;
    private const uint SigdnFileSysPath = 0x80058000;

    /// <summary>
    /// Открывает диалог выбора папок. При multiple = true используется системный диалог с мультивыбором;
    /// если он недоступен, выбирается одна папка через WinRT FolderPicker.
    /// </summary>
    public static async Task<IReadOnlyList<string>> PickFoldersAsync(bool multiple, string? title = null)
    {
        var window = App.MainWindow;
        if (window is null)
        {
            return Array.Empty<string>();
        }

        var hwnd = WindowNative.GetWindowHandle(window);

        if (multiple)
        {
            try
            {
                var picked = PickFoldersWithShellDialog(hwnd, title ?? "Выберите папки", allowMultiple: true);
                if (picked is not null)
                {
                    return picked;
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or EntryPointNotFoundException or NotSupportedException or PlatformNotSupportedException)
            {
                // Системный диалог недоступен — используем WinRT FolderPicker (одна папка).
            }
        }

        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, hwnd);

        var single = await picker.PickSingleFolderAsync();
        return single is null || string.IsNullOrWhiteSpace(single.Path)
            ? Array.Empty<string>()
            : new[] { single.Path };
    }

    /// <summary>Вызывает IFileOpenDialog с FOS_PICKFOLDERS. Возвращает null при ошибке COM (для запасного варианта).</summary>
    private static IReadOnlyList<string>? PickFoldersWithShellDialog(IntPtr hwnd, string title, bool allowMultiple)
    {
        var dialog = (IFileOpenDialog)new FileOpenDialogShell();
        try
        {
            dialog.GetOptions(out var options);
            options |= FosPickFolders | FosForceFileSystem | FosPathMustExist | FosNoChangeDir;
            if (allowMultiple)
            {
                options |= FosAllowMultiSelect;
            }

            dialog.SetOptions(options);
            dialog.SetTitle(title);

            var hr = dialog.Show(hwnd);
            if (hr != 0)
            {
                // Пользователь нажал «Отмена» (0x800704C7) или диалог не открылся.
                return hr == unchecked((int)0x800704C7) ? Array.Empty<string>() : null;
            }

            dialog.GetResults(out var items);
            try
            {
                items.GetCount(out var count);
                var paths = new List<string>((int)count);
                for (uint i = 0; i < count; i++)
                {
                    IShellItem? item = null;
                    try
                    {
                        items.GetItemAt(i, out item);
                        item.GetDisplayName(SigdnFileSysPath, out var path);
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            paths.Add(path);
                        }
                    }
                    finally
                    {
                        if (item is not null)
                        {
                            Marshal.ReleaseComObject(item);
                        }
                    }
                }

                return paths;
            }
            finally
            {
                Marshal.ReleaseComObject(items);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    [ComImport]
    [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialogShell
    {
    }

    /// <summary>IFileOpenDialog (полный набор методов IFileDialog в порядке vtable).</summary>
    [ComImport]
    [Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        [PreserveSig]
        int Show(IntPtr parent);

        void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);

        void SetFileTypeIndex(uint iFileType);

        void GetFileTypeIndex(out uint piFileType);

        void Advise(IntPtr pfde, out uint pdwCookie);

        void Unadvise(uint dwCookie);

        void SetOptions(uint fos);

        void GetOptions(out uint pfos);

        void SetDefaultFolder(IShellItem psi);

        void SetFolder(IShellItem psi);

        void GetFolder(out IShellItem ppsi);

        void GetCurrentSelection(out IShellItem ppsi);

        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);

        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);

        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);

        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);

        void GetResult(out IShellItem ppsi);

        void AddPlace(IShellItem psi, int fdap);

        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);

        void Close(int hr);

        void SetClientGuid(ref Guid guid);

        void ClearClientData();

        void SetFilter(IntPtr pFilter);

        void GetResults(out IShellItemArray ppenum);

        void GetSelectedItems(out IShellItemArray ppsai);
    }

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);

        void GetParent(out IShellItem ppsi);

        void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);

        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport]
    [Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppvOut);

        void GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);

        void GetPropertyDescriptionList(IntPtr keyType, ref Guid riid, out IntPtr ppv);

        void GetAttributes(int attribFlags, uint sfgaoMask, out uint psfgaoAttribs);

        void GetCount(out uint pdwNumItems);

        void GetItemAt(uint dwIndex, out IShellItem ppsi);

        void EnumItems(out IntPtr ppenumShellItems);
    }
}
