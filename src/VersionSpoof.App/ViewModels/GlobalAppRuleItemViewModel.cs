using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class GlobalAppRuleItemViewModel(GlobalAppRule rule) : ObservableObject
{
    public GlobalAppRule Rule => rule;
    public string Target => rule.Target;
    public SpoofProfile Profile => rule.Profile;
    public string Summary => $"{Profile.ProductName} ({Profile.VersionString})";
}
