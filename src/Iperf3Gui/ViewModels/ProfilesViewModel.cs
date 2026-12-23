using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

public partial class ProfilesViewModel : ViewModelBase
{
    private readonly ISettingsService _settings;
    private readonly TestConfigViewModel _config;
    private bool _refreshing;

    public ProfilesViewModel(ISettingsService settings, TestConfigViewModel config)
    {
        _settings = settings;
        _config = config;
        Names = new(settings.Settings.Profiles.Select(p => p.Name));
    }

    public ObservableCollection<string> Names { get; }

    [ObservableProperty] private string? _selected;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _message = "";

    private static Localization L => Localization.Instance;

    partial void OnSelectedChanged(string? value)
    {
        if (_refreshing || value is null) return;
        var profile = _settings.Settings.Profiles.FirstOrDefault(p => p.Name == value);
        if (profile is null) return;
        Name = profile.Name;
        _config.ApplyConfig(profile.Configuration);
        Message = "";
    }

    [RelayCommand]
    private void SaveProfile()
    {
        var name = Name.Trim();
        if (!ValidName(name)) return;
        var profiles = _settings.Settings.Profiles.ToList();
        var index = Find(profiles, name);
        if (index >= 0 && profiles[index].Name != Selected)
        {
            Message = L["ProfileExists"];
            return;
        }
        var profile = new TestProfile(name, _config.ToConfig(supportedOnly: false));
        if (index >= 0) profiles[index] = profile;
        else profiles.Add(profile);
        Persist(profiles, name);
    }

    [RelayCommand]
    private void RenameProfile()
    {
        if (Selected is null) return;
        var name = Name.Trim();
        if (!ValidName(name)) return;
        var profiles = _settings.Settings.Profiles.ToList();
        var index = profiles.FindIndex(p => p.Name == Selected);
        if (index < 0) return;
        var duplicate = Find(profiles, name);
        if (duplicate >= 0 && duplicate != index)
        {
            Message = L["ProfileExists"];
            return;
        }
        profiles[index] = profiles[index] with { Name = name };
        Persist(profiles, name);
    }

    [RelayCommand]
    private void DeleteProfile()
    {
        if (Selected is null) return;
        var profiles = _settings.Settings.Profiles.Where(p => p.Name != Selected).ToList();
        Persist(profiles, null);
    }

    private bool ValidName(string name)
    {
        if (name.Length is > 0 and <= 80) return true;
        Message = L["ProfileNameRequired"];
        return false;
    }

    private static int Find(List<TestProfile> profiles, string name) =>
        profiles.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private void Persist(List<TestProfile> profiles, string? selected)
    {
        var previous = _settings.Settings.Profiles;
        _settings.Settings.Profiles = profiles;
        try
        {
            _settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settings.Settings.Profiles = previous;
            Message = L["ProfileSaveFailed"];
            return;
        }

        _refreshing = true;
        Names.Clear();
        foreach (var profile in profiles) Names.Add(profile.Name);
        Selected = selected;
        Name = selected ?? "";
        _refreshing = false;
        Message = L["ProfileSaved"];
    }
}
