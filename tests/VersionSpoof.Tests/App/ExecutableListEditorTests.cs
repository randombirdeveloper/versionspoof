using System.Collections;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.App;

public sealed class ExecutableListEditorTests
{
    [Fact]
    public void ExclusionsSupportPickerManualInputEditingAndMultipleRemoval()
    {
        var dialogs = new FakeDialogService { NextExecutablePath = @"C:\Apps\First.exe" };
        var clipboard = new FakeClipboardService();
        var editor = new ExecutableListEditor(true, dialogs, TestPaths.CreateLocalization(), clipboard);
        editor.BrowseCommand.Execute(null);
        editor.Input = @"c:\apps\FIRST.exe";
        editor.AddCommand.Execute(null);
        Assert.Single(editor.Items);
        Assert.NotEmpty(editor.Message);
        editor.Input = @"C:\Future\Second.exe";
        editor.AddCommand.Execute(null);
        editor.Selected = editor.Items[1];
        editor.Input = @"C:\Future\Renamed.exe";
        editor.UpdateCommand.Execute(null);
        editor.CopyCommand.Execute(null);
        Assert.Equal(@"C:\Future\Renamed.exe", clipboard.LastCopiedText);
        IList selected = editor.Items.ToArray();
        editor.RemoveCommand.Execute(selected);
        Assert.Empty(editor.Items);
    }

    [Fact]
    public void ImportedExclusionsNormalizeFullPathsAndRejectRelativeEntries()
    {
        var editor = new ExecutableListEditor(true, new FakeDialogService(), TestPaths.CreateLocalization(), new FakeClipboardService());
        editor.Replace("relative.exe\r\nC:\\Apps\\.\\Tool.exe\r\nC:\\Apps\\tool.exe");
        Assert.Equal(@"C:\Apps\Tool.exe", Assert.Single(editor.Items));
    }
}
