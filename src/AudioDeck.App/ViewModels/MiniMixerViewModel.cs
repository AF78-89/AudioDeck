using System.Windows.Input;
using AudioDeck.App.Infrastructure;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.ViewModels;

/// <summary>Mini Mixer: a small always-available window with the pinned (favourite) channels only.</summary>
public sealed class MiniMixerViewModel : ObservableObject
{
    private readonly MiniMixerSettings _settings;
    private readonly Action _requestSave;

    public MiniMixerViewModel(MixerViewModel mixer, MiniMixerSettings settings, Action requestSave, Action openMain)
    {
        Mixer = mixer;
        _settings = settings;
        _requestSave = requestSave;
        OpenMainCommand = new RelayCommand(openMain);
    }

    public MixerViewModel Mixer { get; }

    public ICommand OpenMainCommand { get; }

    public bool IsAlwaysOnTop
    {
        get => _settings.AlwaysOnTop;
        set
        {
            if (_settings.AlwaysOnTop != value)
            {
                _settings.AlwaysOnTop = value;
                OnPropertyChanged();
                _requestSave();
            }
        }
    }
}
