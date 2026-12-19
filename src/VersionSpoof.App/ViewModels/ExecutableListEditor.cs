using System.Collections;
using System.Collections.ObjectModel;
using System.IO;
using VersionSpoof.App.Mvvm;
using VersionSpoof.App.Services;
using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.App.ViewModels;

public sealed class ExecutableListEditor : ObservableObject
{
    private readonly ObservableCollection<string> _items = [];
    private readonly bool _fullPath;
    private readonly int _maxItems;
    private readonly ILocalizationService _localization;
    private string _input = string.Empty;
    private string? _selected;
    private string _messageKey = string.Empty;
    private int _messageLimit;

    public ExecutableListEditor(bool fullPath, IDialogService dialogs, ILocalizationService localization, IClipboardService clipboard, int maxItems = 0)
    {
        _fullPath = fullPath;
        _maxItems = maxItems;
        _localization = localization;
        Items = new(_items);
        BrowseCommand = new RelayCommand(() =>
        {
            var paths = dialogs.BrowseExecutables(localization.GetString("Dialog_ExeFilter"));
            if (paths.Count > 0)
            {
                AddMany(paths);
            }
        });
        AddCommand = new RelayCommand(() => AddMany([Input]), () => !string.IsNullOrWhiteSpace(Input));
        UpdateCommand = new RelayCommand(UpdateSelected, () => Selected is not null && !string.IsNullOrWhiteSpace(Input));
        RemoveCommand = new RelayCommand<IList>(RemoveSelected, selected => selected?.Count > 0);
        CopyCommand = new RelayCommand(() => clipboard.SetText(Selected ?? string.Empty), () => Selected is not null);
        _items.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Count));
            OnPropertyChanged(nameof(Text));
            Changed?.Invoke(this, EventArgs.Empty);
        };
        localization.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Message));
    }

    public event EventHandler? Changed;
    public ReadOnlyObservableCollection<string> Items { get; }
    public int Count => _items.Count;
    public string Text => string.Join(Environment.NewLine, _items);
    public string Message => _messageKey.Length == 0
        ? string.Empty
        : _messageLimit > 0 && _messageKey == "List_LimitReached"
            ? _localization.Format(_messageKey, _messageLimit)
            : _localization.GetString(_messageKey);
    public RelayCommand BrowseCommand { get; }
    public RelayCommand AddCommand { get; }
    public RelayCommand UpdateCommand { get; }
    public RelayCommand<IList> RemoveCommand { get; }
    public RelayCommand CopyCommand { get; }

    public string Input
    {
        get => _input;
        set
        {
            if (SetProperty(ref _input, value))
            {
                AddCommand.RaiseCanExecuteChanged();
                UpdateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? Selected
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value))
            {
                Input = value ?? string.Empty;
                CopyCommand.RaiseCanExecuteChanged();
                UpdateCommand.RaiseCanExecuteChanged();
                RemoveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public void Replace(string text)
    {
        _items.Clear();
        AddMany(text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
    }

    public void AddMany(IEnumerable<string> values)
    {
        var message = string.Empty;
        foreach (var value in values)
        {
            if (!TryNormalize(value, out var normalized))
            {
                message = _fullPath ? "List_InvalidPath" : "List_InvalidName";
            }
            else if (_items.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                message = "List_Duplicate";
            }
            else if (_maxItems > 0 && _items.Count >= _maxItems)
            {
                _messageLimit = _maxItems;
                message = "List_LimitReached";
            }
            else
            {
                _items.Add(normalized);
            }
        }
        if (message.Length == 0)
        {
            Input = string.Empty;
        }
        SetMessage(message);
    }

    private void UpdateSelected()
    {
        var index = Selected is null ? -1 : _items.IndexOf(Selected);
        if (index < 0)
        {
            return;
        }
        if (!TryNormalize(Input, out var normalized))
        {
            SetMessage(_fullPath ? "List_InvalidPath" : "List_InvalidName");
            return;
        }
        if (_items.Where((_, itemIndex) => itemIndex != index).Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            SetMessage("List_Duplicate");
            return;
        }
        _items[index] = normalized;
        Selected = normalized;
        SetMessage(string.Empty);
    }

    private void RemoveSelected(IList? selection)
    {
        foreach (var item in selection?.OfType<string>().ToArray() ?? [])
        {
            _items.Remove(item);
        }
        SetMessage(string.Empty);
    }

    private bool TryNormalize(string raw, out string value)
    {
        value = raw.Trim().Trim('"');
        try
        {
            if (_fullPath)
            {
                if (!Path.IsPathFullyQualified(value))
                {
                    return false;
                }
                value = Path.GetFullPath(value);
                if (value.Length >= 260)
                {
                    return false;
                }
            }
            else
            {
                value = Path.GetFileName(value);
                if (value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    return false;
                }
            }
            return Path.GetFileName(value).Length > 4 &&
                string.Equals(Path.GetExtension(value), ".exe", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private void SetMessage(string key)
    {
        if (key != "List_LimitReached")
        {
            _messageLimit = 0;
        }
        _messageKey = key;
        OnPropertyChanged(nameof(Message));
    }
}
