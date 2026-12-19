using System.Runtime.InteropServices;
using System.Windows;

namespace VersionSpoof.App.Services;

public sealed class WpfClipboardService : IClipboardService
{
    private const int MaxAttempts = 5;
    private const int RetryDelayMs = 15;

    public void SetText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return;
            }
            catch (COMException) when (attempt < MaxAttempts)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch (COMException)
            {
                return;
            }
        }
    }
}
