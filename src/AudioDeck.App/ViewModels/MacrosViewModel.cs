using System.Collections.ObjectModel;
using System.Windows.Input;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.ViewModels;

public sealed record ActionTypeOption(MacroActionType Type, string Label);

/// <summary>Macros page: list on the left, editor on the right. Every edit is saved immediately.</summary>
public sealed class MacrosViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly MacroService _service;
    private readonly TargetCatalog _catalog;
    private readonly Action _requestSave;
    private MacroItemViewModel? _selected;
    private List<PickerOption> _appTargets = [];
    private List<PickerOption> _devices = [];
    private List<PickerOption> _profiles = [];

    public MacrosViewModel(AppSettings settings, MacroService service, TargetCatalog catalog, Action requestSave)
    {
        _settings = settings;
        _service = service;
        _catalog = catalog;
        _requestSave = requestSave;

        AddCommand = new RelayCommand(Add);
        DuplicateCommand = new RelayCommand(Duplicate, () => Selected is not null);
        DeleteCommand = new RelayCommand(Delete, () => Selected is not null);
        TestCommand = new RelayCommand(() => _service.Run(Selected!.Model), () => Selected is not null);

        foreach (var m in settings.Macros)
        {
            Items.Add(new MacroItemViewModel(m, this));
        }

        _service.Changed += (_, _) => RefreshStates();
        Loc.LanguageChanged += (_, _) => RefreshOptions();
        RefreshOptions();
        Selected = Items.FirstOrDefault();
    }

    public ObservableCollection<MacroItemViewModel> Items { get; } = [];

    public MacroItemViewModel? Selected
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

    public ICommand AddCommand { get; }

    public ICommand DuplicateCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand TestCommand { get; }

    public IReadOnlyList<ActionTypeOption> ActionTypes { get; private set; } = [];

    public List<PickerOption> AppTargets
    {
        get => _appTargets;
        private set => Set(ref _appTargets, value);
    }

    public List<PickerOption> Devices
    {
        get => _devices;
        private set => Set(ref _devices, value);
    }

    public List<PickerOption> Profiles
    {
        get => _profiles;
        private set => Set(ref _profiles, value);
    }

    internal TargetCatalog Catalog => _catalog;

    internal int DefaultStep => _settings.DefaultVolumeStep;

    /// <summary>Called when the page becomes visible: running apps / devices / profiles may have changed.</summary>
    public void RefreshOptions()
    {
        ActionTypes = Enum.GetValues<MacroActionType>().Select(t => new ActionTypeOption(t, Loc.Get($"Action.{t}"))).ToList();
        OnPropertyChanged(nameof(ActionTypes));
        AppTargets = _catalog.AppTargets();
        Devices = _catalog.OutputDevices();
        Profiles = _catalog.Profiles();
        RefreshStates();
    }

    internal void OnEdited(bool hotkeysAffected)
    {
        _requestSave();
        if (hotkeysAffected)
        {
            _service.Reload();
        }
        else
        {
            RefreshStates();
        }
    }

    internal MacroItemViewModel? FindById(Guid id) => Items.FirstOrDefault(i => i.Model.Id == id);

    internal IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> Conflicts => _service.Conflicts;

    internal IReadOnlySet<Guid> Unavailable => _service.Unavailable;

    private void RefreshStates()
    {
        foreach (var item in Items)
        {
            item.RefreshState();
        }
    }

    private void Add()
    {
        var macro = new MacroDefinition
        {
            Name = Loc.Format("Macro.NewName", _settings.Macros.Count + 1),
            Actions = [new MacroAction { Type = MacroActionType.VolumeDown, Value = _settings.DefaultVolumeStep }],
        };
        _settings.Macros.Add(macro);
        var item = new MacroItemViewModel(macro, this);
        Items.Add(item);
        Selected = item;
        OnEdited(hotkeysAffected: false);
    }

    private void Duplicate()
    {
        if (Selected is null)
        {
            return;
        }

        var copy = Selected.Model.Duplicate(Loc.Format("Common.CopyOf", Selected.Model.Name));
        _settings.Macros.Insert(_settings.Macros.IndexOf(Selected.Model) + 1, copy);
        var item = new MacroItemViewModel(copy, this);
        Items.Insert(Items.IndexOf(Selected) + 1, item);
        Selected = item;
        OnEdited(hotkeysAffected: true);
    }

    private void Delete()
    {
        if (Selected is null)
        {
            return;
        }

        var index = Items.IndexOf(Selected);
        _settings.Macros.Remove(Selected.Model);
        Items.Remove(Selected);
        Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        OnEdited(hotkeysAffected: true);
    }
}

public sealed class MacroItemViewModel : ObservableObject
{
    private readonly MacrosViewModel _owner;
    private string _stateText = string.Empty;
    private bool _hasProblem;

    public MacroItemViewModel(MacroDefinition model, MacrosViewModel owner)
    {
        Model = model;
        _owner = owner;
        foreach (var a in model.Actions)
        {
            Actions.Add(new MacroActionViewModel(a, this));
        }

        AddActionCommand = new RelayCommand(AddAction);
    }

    public MacroDefinition Model { get; }

    public ObservableCollection<MacroActionViewModel> Actions { get; } = [];

    public ICommand AddActionCommand { get; }

    public MacrosViewModel Owner => _owner;

    public string Name
    {
        get => Model.Name;
        set
        {
            if (Model.Name != value)
            {
                Model.Name = value;
                OnPropertyChanged();
                _owner.OnEdited(hotkeysAffected: false);
            }
        }
    }

    public bool Enabled
    {
        get => Model.Enabled;
        set
        {
            if (Model.Enabled != value)
            {
                Model.Enabled = value;
                OnPropertyChanged();
                _owner.OnEdited(hotkeysAffected: true);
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
            OnPropertyChanged(nameof(HotkeyText));
            _owner.OnEdited(hotkeysAffected: true);
        }
    }

    public string HotkeyText => Model.Hotkey.IsEmpty ? Loc.Get("Hotkey.None") : KeyNames.Format(Model.Hotkey);

    public string Summary => Actions.Count == 0
        ? Loc.Get("Macro.NoActions")
        : string.Join(" · ", Actions.Select(a => a.Summary));

    public string StateText
    {
        get => _stateText;
        private set => Set(ref _stateText, value);
    }

    public bool HasProblem
    {
        get => _hasProblem;
        private set => Set(ref _hasProblem, value);
    }

    public void RefreshState()
    {
        if (_owner.Conflicts.TryGetValue(Model.Id, out var others))
        {
            var names = others.Select(id => _owner.FindById(id)?.Name ?? Loc.Get("Nav.Profiles")).Distinct();
            StateText = Loc.Format("Macro.Conflict", string.Join(", ", names));
            HasProblem = true;
        }
        else if (_owner.Unavailable.Contains(Model.Id))
        {
            StateText = Loc.Get("Macro.Unavailable");
            HasProblem = true;
        }
        else
        {
            StateText = !Model.Enabled ? Loc.Get("Macro.Disabled") : Model.Hotkey.IsEmpty ? Loc.Get("Macro.NoHotkey") : string.Empty;
            HasProblem = false;
        }

        OnPropertyChanged(nameof(HotkeyText));
        OnPropertyChanged(nameof(Summary));
        foreach (var a in Actions)
        {
            a.RefreshSummary();
        }
    }

    internal void OnActionEdited()
    {
        OnPropertyChanged(nameof(Summary));
        _owner.OnEdited(hotkeysAffected: false);
    }

    internal void RemoveAction(MacroActionViewModel action)
    {
        Model.Actions.Remove(action.Model);
        Actions.Remove(action);
        OnActionEdited();
    }

    private void AddAction()
    {
        var model = new MacroAction { Type = MacroActionType.VolumeUp, Value = _owner.DefaultStep };
        Model.Actions.Add(model);
        Actions.Add(new MacroActionViewModel(model, this));
        OnActionEdited();
    }
}

public sealed class MacroActionViewModel : ObservableObject
{
    private readonly MacroItemViewModel _owner;

    public MacroActionViewModel(MacroAction model, MacroItemViewModel owner)
    {
        Model = model;
        _owner = owner;
        RemoveCommand = new RelayCommand(() => _owner.RemoveAction(this));
    }

    public MacroAction Model { get; }

    public MacrosViewModel Editor => _owner.Owner;

    public ICommand RemoveCommand { get; }

    public MacroActionType Type
    {
        get => Model.Type;
        set
        {
            if (Model.Type == value)
            {
                return;
            }

            Model.Type = value;
            if (value is MacroActionType.SetVolume or MacroActionType.SetMasterVolume && Model.Value < 10)
            {
                Model.Value = 50;
            }
            else if (MacroAction.NeedsValue(value) && Model.Value > 25 && value is not (MacroActionType.SetVolume or MacroActionType.SetMasterVolume))
            {
                Model.Value = Editor.DefaultStep;
            }

            if (!MacroAction.NeedsAppTarget(value) && value is not (MacroActionType.SetOutputDevice or MacroActionType.ActivateProfile))
            {
                Model.Target = null;
            }

            OnPropertyChanged(string.Empty);
            _owner.OnActionEdited();
        }
    }

    public string? Target
    {
        get => Model.Target;
        set
        {
            if (Model.Target != value)
            {
                Model.Target = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Summary));
                _owner.OnActionEdited();
            }
        }
    }

    public double Value
    {
        get => Model.Value;
        set
        {
            var v = (int)Math.Round(Math.Clamp(value, 0, 100));
            if (Model.Value != v)
            {
                Model.Value = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ValueText));
                OnPropertyChanged(nameof(Summary));
                _owner.OnActionEdited();
            }
        }
    }

    public string ValueText => $"{Model.Value}%";

    public bool NeedsAppTarget => MacroAction.NeedsAppTarget(Model.Type);

    public bool NeedsValue => MacroAction.NeedsValue(Model.Type);

    public bool NeedsDevice => Model.Type == MacroActionType.SetOutputDevice;

    public bool NeedsProfile => Model.Type == MacroActionType.ActivateProfile;

    public string Summary
    {
        get
        {
            var type = Loc.Get($"Action.{Model.Type}");
            var target = NeedsAppTarget ? Editor.Catalog.LabelFor(Model.Target)
                : NeedsDevice ? Editor.Devices.FirstOrDefault(d => d.Key == Model.Target)?.Label ?? "?"
                : NeedsProfile ? Editor.Profiles.FirstOrDefault(p => p.Key == Model.Target)?.Label ?? "?"
                : null;
            var value = NeedsValue ? $" {Model.Value}%" : string.Empty;
            return target is null ? $"{type}{value}" : $"{type}: {target}{value}";
        }
    }

    public void RefreshSummary() => OnPropertyChanged(nameof(Summary));
}
