using System.Runtime.InteropServices;
using System.Text.Json;

if (args is ["--session-check", var binDirectory, var scenarioDirectory, var presetId])
{
    return SessionCheck.Run(binDirectory, scenarioDirectory, presetId);
}

var version = NativeVersion.Read();
var measurement = JsonSerializer.Serialize(new
{
    ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
    ManagedVersion = Environment.OSVersion.Version.ToString(),
    Win32ReportedVersion = version?.ToString()
});
if (args.Length == 1)
{
    File.WriteAllText(args[0], measurement);
}
else
{
    Console.WriteLine(measurement);
}

return version is null ? 1 : 0;

internal static partial class NativeVersion
{
    public static Version? Read()
    {
        var info = new VersionInformation { Size = (uint)Marshal.SizeOf<VersionInformation>() };
        return GetVersion(ref info)
            ? new Version((int)info.Major, (int)info.Minor, (int)info.Build)
            : null;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetVersionExW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVersion(ref VersionInformation info);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct VersionInformation
    {
        public uint Size;
        public uint Major;
        public uint Minor;
        public uint Build;
        public uint Platform;
        public fixed char ServicePack[128];
    }
}
