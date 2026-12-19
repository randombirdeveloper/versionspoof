using System.Runtime.InteropServices;
using System.Windows.Interop;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Services;

public sealed unsafe partial class TrayIconService : IDisposable
{
    private const uint TrayIconId = 1u;
    private const int WmNull = 0x0000;
    private const int WmApp = 0x8000;
    private const int TrayCallbackMessage = WmApp + 0x201;
    private const int WmLButtonUp = 0x0202;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;

    private const uint NimAdd = 0x00000000u;
    private const uint NimModify = 0x00000001u;
    private const uint NimDelete = 0x00000002u;

    private const uint NifMessage = 0x00000001u;
    private const uint NifIcon = 0x00000002u;
    private const uint NifTip = 0x00000004u;

    private const uint ImageIcon = 1u;
    private const uint LrShared = 0x00008000u;
    private const int IdiApplication = 32512;

    private const uint MfString = 0x00000000u;
    private const uint MfChecked = 0x00000008u;
    private const uint MfPopup = 0x00000010u;
    private const uint MfSeparator = 0x00000800u;

    private const uint TpmRightButton = 0x0002u;
    private const uint TpmNoNotify = 0x0080u;
    private const uint TpmReturnCmd = 0x0100u;

    private const uint CmdOpen = 1u;
    private const uint CmdToggleGlobal = 2u;
    private const uint CmdRefresh = 3u;
    private const uint CmdExit = 4u;
    private const uint CmdQuickPanel = 5u;
    private const uint CmdMinimizeToTray = 6u;
    private const uint CmdCloseAsk = 10u;
    private const uint CmdCloseMinimize = 11u;
    private const uint CmdCloseExit = 12u;
    private const uint CmdPresetBase = 100u;

    private readonly ILocalizationService _localization;
    private readonly uint _taskbarCreatedMessage;
    private HwndSource? _hwndSource;
    private nint _iconHandle;
    private bool _ownsIconHandle;
    private bool _isVisible;
    private bool _globalEnabled;
    private string? _customTooltip;
    private bool _mainWindowVisible = true;
    private CloseBehavior _closeBehavior = CloseBehavior.Ask;
    private string _activePresetId = string.Empty;
    private (string Id, string Label)[] _presets = [];
    private bool _disposed;

    public TrayIconService(ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        _localization = localization;
        _taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
        _localization.LanguageChanged += OnLanguageChanged;
    }

    public event EventHandler? OpenRequested;
    public event EventHandler? QuickPanelRequested;
    public event EventHandler? MinimizeToTrayRequested;
    public event EventHandler? ToggleGlobalRequested;
    public event EventHandler? RefreshStatusRequested;
    public event EventHandler<string>? PresetSelected;
    public event EventHandler<CloseBehavior>? CloseBehaviorChanged;
    public event EventHandler? ExitRequested;

    public bool IsGlobalEnabled => _globalEnabled;
    public bool IsVisible => _isVisible;

    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        EnsureMessageWindow();
        EnsureIconLoaded();

        if (_isVisible)
        {
            ApplyNotifyIcon(NimModify);
            return;
        }

        if (ApplyNotifyIcon(NimAdd))
        {
            _isVisible = true;
        }
    }

    public void Hide()
    {
        if (!_isVisible || _hwndSource is null || _hwndSource.IsDisposed)
        {
            _isVisible = false;
            return;
        }

        var data = CreateBaseData();
        _ = Shell_NotifyIconW(NimDelete, &data);
        _isVisible = false;
    }

    public void UpdateStatus(bool globalEnabled, string? tooltip = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _globalEnabled = globalEnabled;
        _customTooltip = tooltip;

        if (_isVisible)
        {
            _ = ApplyNotifyIcon(NimModify);
        }
    }

    public void UpdateContextState(bool mainWindowVisible, CloseBehavior closeBehavior)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _mainWindowVisible = mainWindowVisible;
        _closeBehavior = closeBehavior;
    }

    public void UpdatePresets(IReadOnlyList<(string Id, string Label)> presets, string activePresetId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(presets);
        _presets = [.. presets];
        _activePresetId = activePresetId ?? string.Empty;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _localization.LanguageChanged -= OnLanguageChanged;

        Hide();

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }

        if (_ownsIconHandle && _iconHandle != 0)
        {
            _ = DestroyIcon(_iconHandle);
        }

        _iconHandle = 0;
        _ownsIconHandle = false;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (!_disposed && _isVisible)
        {
            _ = ApplyNotifyIcon(NimModify);
        }
    }

    private void EnsureMessageWindow()
    {
        if (_hwndSource is not null && !_hwndSource.IsDisposed)
        {
            return;
        }

        var parameters = new HwndSourceParameters("VersionSpoofTrayMessageWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0
        };
        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
    }

    private void EnsureIconLoaded()
    {
        if (_iconHandle != 0)
        {
            return;
        }

        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            nint smallIcon = 0;
            if (ExtractIconExW(processPath, 0, null, &smallIcon, 1u) > 0u && smallIcon != 0)
            {
                _iconHandle = smallIcon;
                _ownsIconHandle = true;
                return;
            }
        }

        _iconHandle = LoadImageW(0, new nint(IdiApplication), ImageIcon, 16, 16, LrShared);
        _ownsIconHandle = false;
    }

    private bool ApplyNotifyIcon(uint message)
    {
        if (_hwndSource is null || _hwndSource.IsDisposed || _hwndSource.Handle == 0)
        {
            return false;
        }

        var data = CreateBaseData();
        data.Flags = NifMessage | NifIcon | NifTip;
        data.CallbackMessage = TrayCallbackMessage;
        data.Icon = _iconHandle;

        var tooltipText = string.IsNullOrWhiteSpace(_customTooltip)
            ? BuildTooltipText()
            : _customTooltip;
        CopyTooltip(data.Tip, tooltipText);

        return Shell_NotifyIconW(message, &data);
    }

    private NotifyIconDataW CreateBaseData()
    {
        return new NotifyIconDataW
        {
            Size = (uint)sizeof(NotifyIconDataW),
            WindowHandle = _hwndSource?.Handle ?? 0,
            Id = TrayIconId
        };
    }

    private string BuildTooltipText()
    {
        var title = _localization.GetString("App_Title");
        var state = _localization.GetString(_globalEnabled ? "Global_Enabled" : "Global_Disabled");
        return $"{title} ({state})";
    }

    private static void CopyTooltip(char* destination, string source)
    {
        var length = Math.Min(source.Length, 127);
        for (var i = 0; i < length; i++)
        {
            destination[i] = source[i];
        }

        destination[length] = '\0';
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == TrayCallbackMessage)
        {
            var notification = (int)(lParam & 0xFFFF);
            if (notification == WmLButtonUp)
            {
                handled = true;
                QuickPanelRequested?.Invoke(this, EventArgs.Empty);
                return 0;
            }

            if (notification == WmLButtonDblClk)
            {
                handled = true;
                OpenRequested?.Invoke(this, EventArgs.Empty);
                return 0;
            }

            if (notification is WmRButtonUp or WmContextMenu)
            {
                handled = true;
                ShowContextMenu();
                return 0;
            }
        }
        else if (_taskbarCreatedMessage != 0u && msg == (int)_taskbarCreatedMessage && _isVisible)
        {
            _ = ApplyNotifyIcon(NimAdd);
        }

        return 0;
    }

    private void ShowContextMenu()
    {
        if (_hwndSource is null || _hwndSource.IsDisposed || _hwndSource.Handle == 0)
        {
            return;
        }

        var menu = CreatePopupMenu();
        if (menu == 0)
        {
            return;
        }

        nint presetMenu = 0;
        nint closeBehaviorMenu = 0;
        var presetMenuAttached = false;
        var closeBehaviorMenuAttached = false;
        var presetCount = Math.Min(_presets.Length, 32);

        uint selectedCommand;
        try
        {
            _ = AppendMenuW(menu, MfString, CmdOpen, _localization.GetString("Tray_Open"));
            _ = AppendMenuW(menu, MfString, CmdQuickPanel, _localization.GetString("Tray_QuickPanel"));
            if (_mainWindowVisible)
            {
                _ = AppendMenuW(menu, MfString, CmdMinimizeToTray, _localization.GetString("Tray_MinimizeToTrayNow"));
            }

            _ = AppendMenuW(menu, MfSeparator, 0u, null);
            _ = AppendMenuW(
                menu,
                MfString | (_globalEnabled ? MfChecked : 0u),
                CmdToggleGlobal,
                _localization.GetString(_globalEnabled ? "Global_Disable" : "Global_Enable"));
            _ = AppendMenuW(menu, MfString, CmdRefresh, _localization.GetString("Global_Refresh"));

            if (presetCount > 0)
            {
                presetMenu = CreatePopupMenu();
                if (presetMenu != 0)
                {
                    for (var i = 0; i < presetCount; i++)
                    {
                        var preset = _presets[i];
                        var flags = MfString | (string.Equals(preset.Id, _activePresetId, StringComparison.OrdinalIgnoreCase) ? MfChecked : 0u);
                        _ = AppendMenuW(presetMenu, flags, CmdPresetBase + (uint)i, preset.Label);
                    }

                    presetMenuAttached = AppendMenuW(menu, MfPopup, (nuint)presetMenu, _localization.GetString("Tray_PresetsMenu"));
                }
            }

            closeBehaviorMenu = CreatePopupMenu();
            if (closeBehaviorMenu != 0)
            {
                _ = AppendMenuW(
                    closeBehaviorMenu,
                    MfString | (_closeBehavior == CloseBehavior.Ask ? MfChecked : 0u),
                    CmdCloseAsk,
                    _localization.GetString("Tray_Close_Ask"));
                _ = AppendMenuW(
                    closeBehaviorMenu,
                    MfString | (_closeBehavior == CloseBehavior.MinimizeToTray ? MfChecked : 0u),
                    CmdCloseMinimize,
                    _localization.GetString("Tray_Close_Minimize"));
                _ = AppendMenuW(
                    closeBehaviorMenu,
                    MfString | (_closeBehavior == CloseBehavior.ExitCompletely ? MfChecked : 0u),
                    CmdCloseExit,
                    _localization.GetString("Tray_Close_Exit"));

                closeBehaviorMenuAttached = AppendMenuW(menu, MfPopup, (nuint)closeBehaviorMenu, _localization.GetString("Tray_CloseBehaviorLabel"));
            }

            _ = AppendMenuW(menu, MfSeparator, 0u, null);
            _ = AppendMenuW(menu, MfString, CmdExit, _localization.GetString("Tray_ExitCompletely"));

            _ = GetCursorPos(out var cursor);
            _ = SetForegroundWindow(_hwndSource.Handle);
            selectedCommand = TrackPopupMenuEx(
                menu,
                TpmReturnCmd | TpmRightButton | TpmNoNotify,
                cursor.X,
                cursor.Y,
                _hwndSource.Handle,
                0);
            _ = PostMessageW(_hwndSource.Handle, WmNull, 0u, 0);
        }
        finally
        {
            if (!presetMenuAttached && presetMenu != 0)
            {
                _ = DestroyMenu(presetMenu);
            }

            if (!closeBehaviorMenuAttached && closeBehaviorMenu != 0)
            {
                _ = DestroyMenu(closeBehaviorMenu);
            }

            _ = DestroyMenu(menu);
        }

        switch (selectedCommand)
        {
            case CmdOpen:
                OpenRequested?.Invoke(this, EventArgs.Empty);
                break;
            case CmdQuickPanel:
                QuickPanelRequested?.Invoke(this, EventArgs.Empty);
                break;
            case CmdMinimizeToTray:
                MinimizeToTrayRequested?.Invoke(this, EventArgs.Empty);
                break;
            case CmdToggleGlobal:
                ToggleGlobalRequested?.Invoke(this, EventArgs.Empty);
                break;
            case CmdRefresh:
                RefreshStatusRequested?.Invoke(this, EventArgs.Empty);
                break;
            case CmdCloseAsk:
                CloseBehaviorChanged?.Invoke(this, CloseBehavior.Ask);
                break;
            case CmdCloseMinimize:
                CloseBehaviorChanged?.Invoke(this, CloseBehavior.MinimizeToTray);
                break;
            case CmdCloseExit:
                CloseBehaviorChanged?.Invoke(this, CloseBehavior.ExitCompletely);
                break;
            case CmdExit:
                ExitRequested?.Invoke(this, EventArgs.Empty);
                break;
            default:
                if (selectedCommand >= CmdPresetBase && selectedCommand < CmdPresetBase + (uint)presetCount)
                {
                    PresetSelected?.Invoke(this, _presets[selectedCommand - CmdPresetBase].Id);
                }
                break;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconDataW
    {
        public uint Size;
        public nint WindowHandle;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public nint Icon;
        public fixed char Tip[128];
        public uint State;
        public uint StateMask;
        public fixed char Info[256];
        public uint TimeoutOrVersion;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid GuidItem;
        public nint BalloonIcon;
    }

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Shell_NotifyIconW(uint dwMessage, NotifyIconDataW* lpData);

    [LibraryImport("shell32.dll", EntryPoint = "ExtractIconExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ExtractIconExW(
        string lpszFile,
        int nIconIndex,
        nint* phiconLarge,
        nint* phiconSmall,
        uint nIcons);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", SetLastError = true)]
    private static partial nint LoadImageW(
        nint hInst,
        nint lpszName,
        uint uType,
        int cxDesired,
        int cyDesired,
        uint fuLoad);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint TrackPopupMenuEx(
        nint hMenu,
        uint uFlags,
        int x,
        int y,
        nint hwnd,
        nint lptpm);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(nint hMenu);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out NativePoint lpPoint);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hWnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string lpString);
}
