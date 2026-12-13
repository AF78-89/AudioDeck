using System.Globalization;
using System.Windows;

namespace AudioDeck.App.Services;

/// <summary>
/// Runtime-switchable localization backed by XAML string dictionaries
/// (Localization/Strings.{lang}.xaml). XAML uses {DynamicResource Key}; code uses <see cref="Get"/>.
/// To add a language: copy Strings.en.xaml, translate, and add the code to <see cref="Supported"/>.
/// </summary>
public static class Loc
{
    public static readonly IReadOnlyList<string> Supported = ["en", "pt-PT"];

    private static ResourceDictionary? _current;

    public static string Current { get; private set; } = "en";

    public static event EventHandler? LanguageChanged;

    /// <param name="language">"auto", "en" or "pt-PT".</param>
    public static void Apply(string language)
    {
        var resolved = Resolve(language);
        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/AudioDeck;component/Localization/Strings.{resolved}.xaml", UriKind.Absolute),
        };

        var merged = Application.Current.Resources.MergedDictionaries;
        if (_current is not null)
        {
            merged.Remove(_current);
        }

        merged.Add(dictionary);
        _current = dictionary;
        Current = resolved;

        var culture = CultureInfo.GetCultureInfo(resolved);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string Get(string key) =>
        Application.Current?.TryFindResource(key) as string ?? key;

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    private static string Resolve(string language)
    {
        if (Supported.Contains(language))
        {
            return language;
        }

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt-PT" : "en";
    }
}
