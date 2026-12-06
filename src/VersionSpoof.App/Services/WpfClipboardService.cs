using System.Windows;

namespace VersionSpoof.App.Services;

public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        Clipboard.SetText(text);
    }
}
