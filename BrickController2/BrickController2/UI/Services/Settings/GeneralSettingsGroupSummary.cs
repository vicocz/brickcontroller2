// Built-in summary of the "General" settings group: the current theme and language, e.g. "Light · English".
using BrickController2.UI.Services.Localization;
using BrickController2.UI.Services.Theme;
using BrickController2.UI.Services.Translation;
using System.ComponentModel;

namespace BrickController2.UI.Services.Settings;

/// <summary>
/// Summary line of the <see cref="SettingsGroupIds.General"/> group. Registered in Autofac as <see cref="ISettingsGroupSummary"/>.
/// </summary>
public class GeneralSettingsGroupSummary : ISettingsGroupSummary
{
    /// <summary>
    /// Separates the parts of the summary.
    /// </summary>
    public const string Separator = " \u00B7 ";

    private readonly IThemeService _themeService;
    private readonly ILocalizationService _localizationService;
    private readonly ITranslationService _translationService;

    /// <summary>
    /// Creates the summary; it reads the same services as <see cref="ThemeSettingsItem"/> and <see cref="LanguageSettingsItem"/>.
    /// </summary>
    public GeneralSettingsGroupSummary(IThemeService themeService, ILocalizationService localizationService, ITranslationService translationService)
    {
        _translationService = translationService;
        _themeService = themeService;
        _localizationService = localizationService;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged
    {
        // the services have no change events: the group re-reads the text whenever it is collapsed or expanded
        add { }
        remove { }
    }

    /// <inheritdoc />
    public string GroupId => SettingsGroupIds.General;

    /// <inheritdoc />
    public string Summary => $"{_translationService.Translate(_themeService.CurrentTheme.ToString())}{Separator}{LanguageText}";

    /// <summary>
    /// The language part: only the "System" option is translated, explicitly selected languages keep their native names.
    /// </summary>
    private string LanguageText => _localizationService.CurrentLanguage == Language.System
        ? _translationService.Translate(nameof(Language.System))
        : _localizationService.CurrentLanguage.ToString();

    /// <inheritdoc />
    public void Attach()
    {
        // nothing to subscribe to
    }

    /// <inheritdoc />
    public void Detach()
    {
        // nothing to unsubscribe from
    }
}
