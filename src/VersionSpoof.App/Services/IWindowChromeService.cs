using System.Windows;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Services;

public interface IWindowChromeService
{
    void ApplyWindowChrome(Window window, AppTheme theme);
}
