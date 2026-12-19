using System.IO;
using System.Runtime.InteropServices;
using VersionSpoof.Infrastructure.Services;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class ShortcutResolverTests
{
    [Fact]
    public void TryResolveReturnsFullUtf16TargetArgumentsAndWorkingDirectory()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"vs_lnk_çğıöşü_{Guid.NewGuid():N}");
        var nestedDir = Path.Combine(tempRoot, "uygulama_klasörü_çğıöşü_uzun_yol_adı", "alt_dizin_çğıöşü_0123456789");
        var targetPath = Path.Combine(nestedDir, "örnek_uygulama_çğıöşü.exe");
        var shortcutPath = Path.Combine(tempRoot, "kısayol_çğıöşü.lnk");
        const string expectedArgs = "--mod \"türkçe çğıöşü\" --flag";

        object? shellLinkObject = null;
        try
        {
            Directory.CreateDirectory(nestedDir);
            File.WriteAllBytes(targetPath, [0x4D, 0x5A]);

            var shellLinkType = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
            Assert.NotNull(shellLinkType);

            shellLinkObject = Activator.CreateInstance(shellLinkType);
            Assert.NotNull(shellLinkObject);

            var shellLink = (IShellLinkW)shellLinkObject;
            var persistFile = (IPersistFile)shellLinkObject;

            shellLink.SetPath(targetPath);
            shellLink.SetArguments(expectedArgs);
            shellLink.SetWorkingDirectory(nestedDir);
            persistFile.Save(shortcutPath, true);

            Marshal.FinalReleaseComObject(shellLinkObject);
            shellLinkObject = null;

            var ok = ShortcutResolver.TryResolve(shortcutPath, out var resolved);

            Assert.True(ok);
            Assert.Equal(targetPath, resolved.TargetPath);
            Assert.Equal(expectedArgs, resolved.Arguments);
            Assert.Equal(nestedDir, resolved.WorkingDirectory);
        }
        finally
        {
            if (shellLinkObject is not null && Marshal.IsComObject(shellLinkObject))
            {
                _ = Marshal.FinalReleaseComObject(shellLinkObject);
            }

            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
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
        void GetPath(nint pszFile, int cchMaxPath, nint pfd, uint fFlags);
        void GetIDList(out nint ppidl);
        void SetIDList(nint pidl);
        void GetDescription(nint pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory(nint pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments(nint pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation(nint pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(nint hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
