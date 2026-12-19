using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Services;

public sealed record ResolvedShortcut(string TargetPath, string Arguments, string WorkingDirectory);

public static class ShortcutResolver
{
    public static bool TryResolve(string shortcutPath, out ResolvedShortcut resolved)
    {
        resolved = new(string.Empty, string.Empty, string.Empty);
        if (string.IsNullOrWhiteSpace(shortcutPath) ||
            !string.Equals(Path.GetExtension(shortcutPath), ".lnk", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(shortcutPath))
        {
            return false;
        }

        object? shellLinkObject = null;
        try
        {
            var shellLinkType = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
            if (shellLinkType is null)
            {
                return false;
            }

            shellLinkObject = Activator.CreateInstance(shellLinkType);
            if (shellLinkObject is not IPersistFile persistFile || shellLinkObject is not IShellLinkW shellLink)
            {
                return false;
            }

            persistFile.Load(shortcutPath, 0u);
            var targetBuffer = new char[1024];
            shellLink.GetPath(targetBuffer, targetBuffer.Length, nint.Zero, 0u);
            var target = ExtractNullTerminated(targetBuffer);
            if (string.IsNullOrWhiteSpace(target))
            {
                return false;
            }

            var argsBuffer = new char[2048];
            shellLink.GetArguments(argsBuffer, argsBuffer.Length);
            var arguments = ExtractNullTerminated(argsBuffer);

            var workDirBuffer = new char[1024];
            shellLink.GetWorkingDirectory(workDirBuffer, workDirBuffer.Length);
            var workDir = ExtractNullTerminated(workDirBuffer);

            resolved = new(target, arguments, workDir);
            return true;
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
        finally
        {
            if (shellLinkObject is not null && Marshal.IsComObject(shellLinkObject))
            {
                _ = Marshal.FinalReleaseComObject(shellLinkObject);
            }
        }
    }

    private static string ExtractNullTerminated(char[] buffer)
    {
        var end = Array.IndexOf(buffer, '\0');
        return end >= 0 ? new string(buffer, 0, end).Trim() : new string(buffer).Trim();
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string? pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] pszFile, int cchMaxPath, nint pfd, uint fFlags);
        void GetIDList(out nint ppidl);
        void SetIDList(nint pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.U2, SizeParamIndex = 1)] char[] pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(nint hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
