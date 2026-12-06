using System.Windows;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Services;

public sealed class WpfThemeService : IThemeService
{
    private const string DarkPaletteUri = "Themes/DarkPalette.xaml";
    private const string LightPaletteUri = "Themes/LightPalette.xaml";

    public AppTheme CurrentTheme { get; private set; } = AppTheme.Dark;

    public event EventHandler<AppTheme>? ThemeChanged;

    public void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;

        var app = Application.Current;
        if (app is not null)
        {
            var merged = app.Resources.MergedDictionaries;
            var targetUri = theme == AppTheme.Dark ? DarkPaletteUri : LightPaletteUri;
            var existingPaletteIndex = -1;

            for (var i = 0; i < merged.Count; i++)
            {
                var source = merged[i].Source?.OriginalString ?? string.Empty;
                if (source.EndsWith("DarkPalette.xaml", StringComparison.OrdinalIgnoreCase) ||
                    source.EndsWith("LightPalette.xaml", StringComparison.OrdinalIgnoreCase))
                {
                    existingPaletteIndex = i;
                    break;
                }
            }

            var newPalette = new ResourceDictionary
            {
                Source = new Uri(targetUri, UriKind.Relative)
            };

            if (existingPaletteIndex >= 0)
            {
                merged[existingPaletteIndex] = newPalette;
            }
            else
            {
                merged.Insert(0, newPalette);
            }
        }

        ThemeChanged?.Invoke(this, theme);
    }
}
