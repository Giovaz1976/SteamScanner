using System.Windows;
using SteamScanner.Models;

namespace SteamScanner.Views;

/// <summary>
/// Swaps the theme resource dictionary merged into <see cref="Application.Resources"/>. Every color
/// in the window is bound with <c>DynamicResource</c>, so swapping the dictionary updates the whole
/// UI immediately — no restart needed.
/// </summary>
public static class ThemeManager
{
    private const string LightThemeUri = "Views/Themes/LightTheme.xaml";
    private const string DarkThemeUri = "Views/Themes/DarkTheme.xaml";

    public static void Apply(AppTheme theme)
    {
        var app = Application.Current;
        if (app == null)
        {
            return;
        }

        var newDictionary = new ResourceDictionary
        {
            Source = new Uri(theme == AppTheme.Dark ? DarkThemeUri : LightThemeUri, UriKind.Relative)
        };

        var dictionaries = app.Resources.MergedDictionaries;
        var existingThemeDictionary = dictionaries.FirstOrDefault(IsThemeDictionary);

        if (existingThemeDictionary != null)
        {
            dictionaries[dictionaries.IndexOf(existingThemeDictionary)] = newDictionary;
        }
        else
        {
            dictionaries.Add(newDictionary);
        }
    }

    private static bool IsThemeDictionary(ResourceDictionary dictionary) =>
        dictionary.Source != null &&
        (dictionary.Source.OriginalString.Contains("LightTheme") || dictionary.Source.OriginalString.Contains("DarkTheme"));
}
