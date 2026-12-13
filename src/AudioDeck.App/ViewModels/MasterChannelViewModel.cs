using AudioDeck.App.Services;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Mixer;

namespace AudioDeck.App.ViewModels;

/// <summary>The default output device's endpoint volume ("Master").</summary>
public sealed class MasterChannelViewModel : ChannelViewModelBase
{
    private readonly ChannelRegistry _registry;
    private string _deviceName = string.Empty;

    public MasterChannelViewModel(ChannelRegistry registry)
    {
        _registry = registry;
        Name = Loc.Get("Channel.Master");
        IsActive = true;
    }

    public override bool IsMaster => true;

    public string DeviceName
    {
        get => _deviceName;
        private set => Set(ref _deviceName, value);
    }

    public void Update(MasterInfo master)
    {
        DeviceName = master.DeviceName;
        DetailTooltip = master.DeviceName;
        ApplyModel(master.Volume, master.IsMuted);
        RefreshStatus();
    }

    public override void RefreshLocalization()
    {
        Name = Loc.Get("Channel.Master");
        base.RefreshLocalization();
    }

    protected override void RefreshStatus() =>
        StatusText = IsMuted ? Loc.Get("Channel.Muted") : DeviceName;

    protected override void OnUserVolume(float volume) => _registry.SetMasterVolume(volume);

    protected override void OnUserMute(bool muted) => _registry.SetMasterMute(muted);
}
