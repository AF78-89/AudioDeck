using AudioDeck.Core.Audio;
using AudioDeck.Core.Games;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>Game detection with the user's overrides ("Mark as game" / "Not a game").</summary>
public sealed class GameService
{
    private readonly AppSettings _settings;
    private readonly ChannelRegistry _registry;
    private readonly Action _requestSave;

    public GameService(AppSettings settings, ChannelRegistry registry, Action requestSave)
    {
        _settings = settings;
        _registry = registry;
        _requestSave = requestSave;
    }

    public event EventHandler? Changed;

    public bool IsGame(AppKey key) =>
        !key.IsSpecial &&
        GameDetector.IsLikelyGame(key.Value, _registry.Find(key)?.ExecutablePath, _settings.Games.ForcedGames, _settings.Games.NotGames);

    public bool IsGame(string appKey) => IsGame(new AppKey(appKey));

    public void Toggle(AppKey key)
    {
        var now = IsGame(key);
        _settings.Games.ForcedGames.Remove(key.Value);
        _settings.Games.NotGames.Remove(key.Value);
        (now ? _settings.Games.NotGames : _settings.Games.ForcedGames).Add(key.Value);
        _requestSave();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
