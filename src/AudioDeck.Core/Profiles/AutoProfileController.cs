namespace AudioDeck.Core.Profiles;

public enum AutoProfileAction
{
    None,

    /// <summary>A trigger app started: activate <see cref="AutoProfileDecision.ProfileId"/>.</summary>
    Activate,

    /// <summary>The trigger app closed: go back to what was active before (profile or saved volumes).</summary>
    Restore,
}

public readonly record struct AutoProfileDecision(AutoProfileAction Action, Guid ProfileId = default, Guid? RestoreProfileId = null);

/// <summary>
/// Decides automatic profile switching from the set of running executables.
/// The first profile (in list order) whose trigger app is running wins. When it stops, the
/// previously active profile is restored (or, if none, the volumes saved before activation).
/// Pure state machine: the app polls running processes and applies decisions.
/// </summary>
public sealed class AutoProfileController
{
    private Guid? _autoActive;
    private Guid? _previous;

    public Guid? AutoActiveProfileId => _autoActive;

    public AutoProfileDecision Evaluate(IReadOnlySet<string> runningApps, IReadOnlyList<AudioProfile> profiles, Guid? currentProfileId)
    {
        var wanted = profiles.FirstOrDefault(p => p.AutoActivateApps.Any(a => runningApps.Contains(a.ToLowerInvariant())));

        if (wanted is not null)
        {
            if (_autoActive == wanted.Id)
            {
                return default;
            }

            // Keep the original "previous" if we move from one automatic profile to another.
            if (_autoActive is null)
            {
                _previous = currentProfileId;
            }

            _autoActive = wanted.Id;
            return new AutoProfileDecision(AutoProfileAction.Activate, wanted.Id);
        }

        if (_autoActive is not null)
        {
            var restore = _previous;
            _autoActive = null;
            _previous = null;
            return new AutoProfileDecision(AutoProfileAction.Restore, default, restore);
        }

        return default;
    }

    /// <summary>The user picked a profile manually: it becomes the one to restore later.</summary>
    public void OnManualActivation(Guid? profileId)
    {
        if (_autoActive is not null)
        {
            _previous = profileId;
        }
    }
}
