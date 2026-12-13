namespace AudioDeck.Core.Games;

/// <summary>
/// Heuristic game detection, used by the "@game" target in macros and profiles and by the "Game"
/// badge. Based only on the executable path/name (no process inspection, anti-cheat safe).
/// The user can force an app to be (or not be) a game.
/// </summary>
public static class GameDetector
{
    private static readonly string[] GameFolders =
    [
        @"\steamapps\common\",
        @"\epic games\",
        @"\gog galaxy\games\",
        @"\gog games\",
        @"\xboxgames\",
        @"\riot games\",
        @"\ubisoft game launcher\games\",
        @"\ea games\",
        @"\origin games\",
        @"\battle.net\",
        @"\rockstar games\",
        @"\amazon games\library\",
        @"\itch\apps\",
    ];

    /// <summary>Launchers and helpers that live in game folders but are not games.</summary>
    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam.exe", "steamwebhelper.exe", "epicgameslauncher.exe", "epicwebhelper.exe", "galaxyclient.exe",
        "riotclientservices.exe", "riotclientux.exe", "riotclientuxrender.exe", "battle.net.exe", "agent.exe",
        "upc.exe", "ubisoftconnect.exe", "eadesktop.exe", "origin.exe", "rockstarlauncher.exe", "socialclubhelper.exe",
        "crashreportclient.exe", "unitycrashhandler64.exe", "easyanticheat.exe", "easyanticheat_eos.exe",
    };

    private static readonly HashSet<string> KnownGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "valorant-win64-shipping.exe", "league of legends.exe", "cs2.exe", "csgo.exe", "dota2.exe",
        "fortniteclient-win64-shipping.exe", "r5apex.exe", "r5apex_dx12.exe", "gta5.exe", "gta5_enhanced.exe", "overwatch.exe",
        "rocketleague.exe", "rainbowsix.exe", "rainbowsix_vulkan.exe", "eldenring.exe", "cod.exe", "modernwarfare.exe",
        "minecraft.windows.exe", "robloxplayerbeta.exe", "pubg-win64-shipping.exe", "tslgame.exe", "destiny2.exe",
        "witcher3.exe", "cyberpunk2077.exe", "bf2042.exe", "marvel-win64-shipping.exe", "helldivers2.exe",
    };

    public static bool IsLikelyGame(string appKey, string? executablePath, ICollection<string> forcedGames, ICollection<string> forcedNotGames)
    {
        if (forcedNotGames.Contains(appKey))
        {
            return false;
        }

        if (forcedGames.Contains(appKey) || KnownGames.Contains(appKey))
        {
            return true;
        }

        if (NotGames.Contains(appKey) || string.IsNullOrEmpty(executablePath))
        {
            return false;
        }

        var path = executablePath.ToLowerInvariant();
        return GameFolders.Any(f => path.Contains(f, StringComparison.Ordinal));
    }

    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "opera_gx.exe", "brave.exe", "vivaldi.exe",
        "arc.exe", "zen.exe", "librewolf.exe", "waterfox.exe", "iexplore.exe",
    };

    public static bool IsBrowser(string appKey) => Browsers.Contains(appKey);
}
