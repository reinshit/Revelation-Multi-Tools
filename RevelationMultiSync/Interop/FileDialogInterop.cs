using System.Linq;
using System.Runtime.InteropServices;

namespace RevelationMultiSync;

/// <summary>Classic Win32 Common Item Dialog (IFileDialog) save picker. The WinRT
/// <c>FileSavePicker</c> crashes in an elevated (requireAdministrator) process because its broker
/// can't be reached; this in-process COM dialog works under elevation. Call on the UI (STA) thread.</summary>
internal static class Win32SaveDialog
{
    public static string? PickSave(nint owner, string suggestedName, string ext, string filterName)
    {
        IFileDialog dlg = (IFileDialog)new FileSaveDialogRcw();
        try
        {
            var specs = new[] { new COMDLG_FILTERSPEC { pszName = filterName, pszSpec = "*." + ext } };
            dlg.SetFileTypes((uint)specs.Length, specs);
            dlg.SetDefaultExtension(ext);
            dlg.SetFileName(suggestedName);

            const int CANCELLED = unchecked((int)0x800704C7); // HRESULT_FROM_WIN32(ERROR_CANCELLED)
            int hr = dlg.Show(owner);
            if (hr == CANCELLED) return null;
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);

            dlg.GetResult(out IShellItem item);
            try
            {
                item.GetDisplayName(SIGDN_FILESYSPATH, out nint p);
                string path = Marshal.PtrToStringUni(p) ?? "";
                Marshal.FreeCoTaskMem(p);
                return string.IsNullOrEmpty(path) ? null : path;
            }
            finally { Marshal.ReleaseComObject(item); }
        }
        finally { Marshal.ReleaseComObject(dlg); }
    }

    private const uint SIGDN_FILESYSPATH = 0x80058000;
}

/// <summary>Classic Win32 IFileOpenDialog picker (same elevation-safe reason as the save dialog).
/// Single-select; returns the chosen path or null if cancelled. Call on the UI (STA) thread.</summary>
internal static class Win32OpenDialog
{
    public static string? PickOpen(nint owner, params (string name, string spec)[] filters)
    {
        IFileDialog dlg = (IFileDialog)new FileOpenDialogRcw();
        try
        {
            var specs = filters
                .Select(f => new COMDLG_FILTERSPEC { pszName = f.name, pszSpec = f.spec })
                .ToArray();
            dlg.SetFileTypes((uint)specs.Length, specs);

            const int CANCELLED = unchecked((int)0x800704C7);
            int hr = dlg.Show(owner);
            if (hr == CANCELLED) return null;
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);

            dlg.GetResult(out IShellItem item);
            try
            {
                item.GetDisplayName(0x80058000, out nint p);  // SIGDN_FILESYSPATH
                string path = Marshal.PtrToStringUni(p) ?? "";
                Marshal.FreeCoTaskMem(p);
                return string.IsNullOrEmpty(path) ? null : path;
            }
            finally { Marshal.ReleaseComObject(item); }
        }
        finally { Marshal.ReleaseComObject(dlg); }
    }
}

[ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
internal class FileOpenDialogRcw { }

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct COMDLG_FILTERSPEC
{
    [MarshalAs(UnmanagedType.LPWStr)] public string pszName;
    [MarshalAs(UnmanagedType.LPWStr)] public string pszSpec;
}

[ComImport, Guid("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B")]
internal class FileSaveDialogRcw { }

[ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFileDialog
{
    [PreserveSig] int Show(nint parent);                                                 // IModalWindow
    void SetFileTypes(uint cFileTypes, [In, MarshalAs(UnmanagedType.LPArray)] COMDLG_FILTERSPEC[] rgFilterSpec);
    void SetFileTypeIndex(uint iFileType);
    void GetFileTypeIndex(out uint piFileType);
    void Advise(nint pfde, out uint pdwCookie);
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
    void Close([MarshalAs(UnmanagedType.Error)] int hr);
    void SetClientGuid(ref Guid guid);
    void ClearClientData();
    void SetFilter(nint pFilter);
}

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    void BindToHandler(nint pbc, ref Guid bhid, ref Guid riid, out nint ppv);
    void GetParent(out IShellItem ppsi);
    void GetDisplayName(uint sigdnName, out nint ppszName);
    void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
    void Compare(IShellItem psi, uint hint, out int piOrder);
}
