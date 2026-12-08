// Well-known group ids of the settings page; each id is also the translation key of the group header.
namespace BrickController2.UI.Services.Settings;

/// <summary>
/// Group ids used by the built-in settings rows. Platform rows may use these or their own ids
/// (a new id creates a new group; add a translation entry with the same key for a localized header).
/// </summary>
public static class SettingsGroupIds
{
    /// <summary>
    /// General application settings (theme, language); default group of every row.
    /// </summary>
    public const string General = "General";

    /// <summary>
    /// Settings of input devices and sensors.
    /// </summary>
    public const string Input = "Input";
}
