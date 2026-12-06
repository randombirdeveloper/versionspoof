namespace VersionSpoof.App.Services;

public interface IDialogService
{
    string? BrowseExecutable(string filter);
    string? BrowseFolder();
    string? SaveFile(string title, string filter, string defaultFileName);
    string? OpenFile(string title, string filter);
}
