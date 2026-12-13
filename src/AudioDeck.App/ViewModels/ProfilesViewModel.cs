using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Profiles;
using AudioDeck.Core.Settings;
using Microsoft.Win32;

namespace AudioDeck.App.ViewModels;

/// <summary>Profiles page: create/edit/duplicate/delete, activate, auto-activation, export/import.</summary>
public sealed class ProfilesViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly ProfileService _service;
    private readonly TargetCatalog _catalog;
    private ProfileItemViewModel? _selected;
    private List<PickerOption> _appTargets = [];
    private List<PickerOption> _runningApps = [];

    public ProfilesViewModel(AppSettings settings, ProfileService service, TargetCatalog catalog)
    {
        _settings = settings;
        _service = service;
        _catalog = catalog;

        AddCommand = new RelayCommand(Add);
        DuplicateCommand = new RelayCommand(Duplicate, () => Selected is not null);
        DeleteCommand = new RelayCommand(Delete, () => Selected is not null);
        ActivateCommand = new RelayCommand(() => _service.Activate(Selected?.Model.Id), () => Selected is not null && !Selected.IsActive);
        DeactivateCommand = new RelayCommand(() => _service.Activate(null), () => _service.HasActive);
        ExportCommand = new RelayCommand(Export, () => Items.Count > 0);
        ImportCommand = new RelayCommand(Import);

        foreach (var p in settings.Profiles)
        {
            Items.Add(new ProfileItemViewModel(p, this));
        }

        _service.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProfileService.Active))
            {
                foreach (var i in Items)
                {
                    i.RefreshActive();
                }

                CommandManager.InvalidateRequerySuggested();
            }
        };
        Selected = Items.FirstOrDefault(i => i.IsActive) ?? Items.FirstOrDefault();
    }

    public ObservableCollection<ProfileItemViewModel> Items { get; } = [];

    public ProfileItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool HasSelection => Selected is not null;

    public string ActiveName => _service.ActiveName;

    public List<PickerOption> AppTargets
    {
        get => _appTargets;
        private set => Set(ref _appTargets, value);
    }

    public List<PickerOption> RunningApps
    {
        get => _runningApps;
        private set => Set(ref _runningApps, value);
    }

    public ICommand AddCommand { get; }

    public ICommand DuplicateCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ActivateCommand { get; }

    public ICommand DeactivateCommand { get; }

    public ICommand ExportCommand { get; }

    public ICommand ImportCommand { get; }

    internal TargetCatalog Catalog => _catalog;

    internal Guid? ActiveId => _service.Active?.Id;

    public void RefreshOptions()
    {
        AppTargets = _catalog.AppTargets();
        RunningApps = _catalog.RunningApps();
    }

    internal void OnEdited(ProfileItemViewModel item, bool hotkeysAffected)
    {
        _service.NotifyProfilesChanged(); // saves; reloads hotkeys through MacroService
        if (item.IsActive)
        {
            _service.ApplyActive();
        }

        _ = hotkeysAffected;
    }

    private void Add()
    {
        var profile = new AudioProfile { Name = Loc.Format("Profile.NewName", _settings.Profiles.Count + 1) };
        _settings.Profiles.Add(profile);
        var item = new ProfileItemViewModel(profile, this);
        Items.Add(item);
        Selected = item;
        _service.NotifyProfilesChanged();
    }

    private void Duplicate()
    {
        if (Selected is null)
        {
            return;
        }

        var copy = Selected.Model.Duplicate(Loc.Format("Common.CopyOf", Selected.Model.Name));
        _settings.Profiles.Insert(_settings.Profiles.IndexOf(Selected.Model) + 1, copy);
        var item = new ProfileItemViewModel(copy, this);
        Items.Insert(Items.IndexOf(Selected) + 1, item);
        Selected = item;
        _service.NotifyProfilesChanged();
    }

    private void Delete()
    {
        if (Selected is null)
        {
            return;
        }

        var index = Items.IndexOf(Selected);
        _settings.Profiles.Remove(Selected.Model);
        Items.Remove(Selected);
        Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        _service.NotifyProfilesChanged();
    }

    private void Export()
    {
        var dialog = new SaveFileDialog
        {
            FileName = "AudioDeck-profiles.json",
            Filter = "AudioDeck profiles (*.json)|*.json",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            ProfileTransfer.Export(dialog.FileName, _settings.Profiles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Profile export failed", ex);
            MessageBox.Show(Loc.Get("Profile.ExportFailed"), "AudioDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Import()
    {
        var dialog = new OpenFileDialog { Filter = "AudioDeck profiles (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var imported = ProfileTransfer.Import(dialog.FileName);
            foreach (var p in imported)
            {
                _settings.Profiles.Add(p);
                Items.Add(new ProfileItemViewModel(p, this));
            }

            Selected = Items.LastOrDefault();
            _service.NotifyProfilesChanged();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Error("Profile import failed", ex);
            MessageBox.Show(Loc.Get("Profile.ImportFailed"), "AudioDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

public sealed class ProfileItemViewModel : ObservableObject
{
    private readonly ProfilesViewModel _owner;
    private string? _newAutoApp;

    public ProfileItemViewModel(AudioProfile model, ProfilesViewModel owner)
    {
        Model = model;
        _owner = owner;
        foreach (var r in model.Rules)
        {
            Rules.Add(new ProfileRuleViewModel(r, this));
        }

        foreach (var a in model.AutoActivateApps)
        {
            AutoApps.Add(a);
        }

        AddRuleCommand = new RelayCommand(AddRule);
        AddAutoAppCommand = new RelayCommand(AddAutoApp, () => !string.IsNullOrWhiteSpace(NewAutoApp));
        RemoveAutoAppCommand = new RelayCommand<string>(RemoveAutoApp);
    }

    public AudioProfile Model { get; }

    public ProfilesViewModel Owner => _owner;

    public ObservableCollection<ProfileRuleViewModel> Rules { get; } = [];

    public ObservableCollection<string> AutoApps { get; } = [];

    public ICommand AddRuleCommand { get; }

    public ICommand AddAutoAppCommand { get; }

    public ICommand RemoveAutoAppCommand { get; }

    public bool IsActive => _owner.ActiveId == Model.Id;

    public string Name
    {
        get => Model.Name;
        set
        {
            if (Model.Name != value)
            {
                Model.Name = value;
                OnPropertyChanged();
                _owner.OnEdited(this, hotkeysAffected: false);
            }
        }
    }

    public HotkeyBinding Hotkey
    {
        get => Model.Hotkey;
        set
        {
            var v = value ?? new HotkeyBinding();
            if (v.Modifiers == Model.Hotkey.Modifiers && v.VirtualKey == Model.Hotkey.VirtualKey)
            {
                return;
            }

            Model.Hotkey = v.Clone();
            OnPropertyChanged();
            OnPropertyChanged(nameof(Summary));
            _owner.OnEdited(this, hotkeysAffected: true);
        }
    }

    public bool HasOthersVolume
    {
        get => Model.OthersVolume is not null;
        set
        {
            if (HasOthersVolume == value)
            {
                return;
            }

            Model.OthersVolume = value ? 20 : null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(OthersVolume));
            OnPropertyChanged(nameof(OthersVolumeText));
            _owner.OnEdited(this, hotkeysAffected: false);
        }
    }

    public double OthersVolume
    {
        get => Model.OthersVolume ?? 20;
        set
        {
            var v = (int)Math.Round(Math.Clamp(value, 0, 100));
            if (Model.OthersVolume != v && HasOthersVolume)
            {
                Model.OthersVolume = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(OthersVolumeText));
                _owner.OnEdited(this, hotkeysAffected: false);
            }
        }
    }

    public string OthersVolumeText => $"{Model.OthersVolume ?? 20}%";

    public string? NewAutoApp
    {
        get => _newAutoApp;
        set
        {
            if (Set(ref _newAutoApp, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string Summary
    {
        get
        {
            var parts = new List<string> { Loc.Format("Profile.RuleCount", Model.Rules.Count) };
            if (Model.AutoActivateApps.Count > 0)
            {
                parts.Add(Loc.Get("Profile.Auto"));
            }

            if (!Model.Hotkey.IsEmpty)
            {
                parts.Add(KeyNames.Format(Model.Hotkey));
            }

            return string.Join(" · ", parts);
        }
    }

    public void RefreshActive() => OnPropertyChanged(nameof(IsActive));

    internal void OnRuleEdited()
    {
        OnPropertyChanged(nameof(Summary));
        _owner.OnEdited(this, hotkeysAffected: false);
    }

    internal void RemoveRule(ProfileRuleViewModel rule)
    {
        Model.Rules.Remove(rule.Model);
        Rules.Remove(rule);
        OnRuleEdited();
    }

    private void AddRule()
    {
        var rule = new ProfileRule { Target = MacroTargets.Game, Volume = 100 };
        Model.Rules.Add(rule);
        Rules.Add(new ProfileRuleViewModel(rule, this));
        OnRuleEdited();
    }

    private void AddAutoApp()
    {
        var app = NewAutoApp?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(app) || Model.AutoActivateApps.Contains(app))
        {
            return;
        }

        if (!app.EndsWith(".exe", StringComparison.Ordinal))
        {
            app += ".exe";
        }

        Model.AutoActivateApps.Add(app);
        AutoApps.Add(app);
        NewAutoApp = null;
        OnRuleEdited();
    }

    private void RemoveAutoApp(string? app)
    {
        if (app is null)
        {
            return;
        }

        Model.AutoActivateApps.Remove(app);
        AutoApps.Remove(app);
        OnRuleEdited();
    }
}

public sealed class ProfileRuleViewModel : ObservableObject
{
    private readonly ProfileItemViewModel _owner;

    public ProfileRuleViewModel(ProfileRule model, ProfileItemViewModel owner)
    {
        Model = model;
        _owner = owner;
        RemoveCommand = new RelayCommand(() => _owner.RemoveRule(this));
    }

    public ProfileRule Model { get; }

    public ProfilesViewModel Editor => _owner.Owner;

    public ICommand RemoveCommand { get; }

    public string Target
    {
        get => Model.Target;
        set
        {
            if (!string.IsNullOrEmpty(value) && Model.Target != value)
            {
                Model.Target = value;
                OnPropertyChanged();
                _owner.OnRuleEdited();
            }
        }
    }

    public bool SetsVolume
    {
        get => Model.Volume is not null;
        set
        {
            if (SetsVolume == value)
            {
                return;
            }

            Model.Volume = value ? 50 : null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Volume));
            OnPropertyChanged(nameof(VolumeText));
            _owner.OnRuleEdited();
        }
    }

    public double Volume
    {
        get => Model.Volume ?? 50;
        set
        {
            var v = (int)Math.Round(Math.Clamp(value, 0, 100));
            if (Model.Volume != v && SetsVolume)
            {
                Model.Volume = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VolumeText));
                _owner.OnRuleEdited();
            }
        }
    }

    public string VolumeText => Model.Volume is { } v ? $"{v}%" : "—";

    public bool Mute
    {
        get => Model.Mute;
        set
        {
            if (Model.Mute != value)
            {
                Model.Mute = value;
                OnPropertyChanged();
                _owner.OnRuleEdited();
            }
        }
    }
}
