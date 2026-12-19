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

    [Fact]
    public void RejectsBareExtensionPathsAtOrAbove260CharsAndEnforcesMaxItems()
    {
        var localization = TestPaths.CreateLocalization("en");
        var editor = new ExecutableListEditor(true, new FakeDialogService(), localization, new FakeClipboardService(), maxItems: 64);

        editor.Input = @"C:\Apps\.exe";
        editor.AddCommand.Execute(null);
        Assert.Empty(editor.Items);
        Assert.Equal(localization.GetString("List_InvalidPath"), editor.Message);

        var nameOnlyEditor = new ExecutableListEditor(false, new FakeDialogService(), localization, new FakeClipboardService());
        nameOnlyEditor.Input = ".exe";
        nameOnlyEditor.AddCommand.Execute(null);
        Assert.Empty(nameOnlyEditor.Items);
        Assert.Equal(localization.GetString("List_InvalidName"), nameOnlyEditor.Message);

        var prefix = @"C:\Apps\";
        var suffix = ".exe";
        var longPath = prefix + new string('a', 260 - prefix.Length - suffix.Length) + suffix;
        Assert.Equal(260, longPath.Length);
        editor.Input = longPath;
        editor.AddCommand.Execute(null);
        Assert.Empty(editor.Items);
        Assert.Equal(localization.GetString("List_InvalidPath"), editor.Message);

        var entries = Enumerable.Range(1, 64).Select(i => $@"C:\Apps\app{i}.exe");
        editor.AddMany(entries);
        Assert.Equal(64, editor.Items.Count);

        editor.Input = @"C:\Apps\app65.exe";
        editor.AddCommand.Execute(null);
        Assert.Equal(64, editor.Items.Count);
        Assert.Equal(localization.Format("List_LimitReached", 64), editor.Message);
    }
}
