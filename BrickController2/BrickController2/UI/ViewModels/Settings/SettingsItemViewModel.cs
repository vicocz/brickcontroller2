// View model of one row of the settings page: wraps an ISettingsItem and translates its title key for display.
using BrickController2.UI.Services.Settings;
using BrickController2.UI.Services.Translation;

namespace BrickController2.UI.ViewModels.Settings;

/// <summary>
/// One row of the settings page as bound by the view. The row's state and command are bound through <see cref="Item"/>,
/// only the label is resolved here so the items themselves carry translation keys instead of translated text.
/// </summary>
public class SettingsItemViewModel
{
    private readonly ITranslationService _translationService;

    /// <summary>
    /// Creates the row view model.
    /// </summary>
    /// <param name="item">The wrapped settings row.</param>
    /// <param name="translationService">Resolves <see cref="ISettingsItem.TitleKey"/>.</param>
    public SettingsItemViewModel(ISettingsItem item, ITranslationService translationService)
    {
        Item = item;
        _translationService = translationService;
    }

    /// <summary>
    /// The wrapped settings row.
    /// </summary>
    public ISettingsItem Item { get; }

    /// <summary>
    /// Translated label of the row.
    /// </summary>
    public string Title => _translationService.Translate(Item.TitleKey);

    /// <summary>
    /// Creates the matching view model: <see cref="SettingsToggleItemViewModel"/> for toggle rows, otherwise a picker row.
    /// </summary>
    public static SettingsItemViewModel Create(ISettingsItem item, ITranslationService translationService)
        => item is ISettingsToggleItem toggleItem
            ? new SettingsToggleItemViewModel(toggleItem, translationService)
            : new SettingsItemViewModel(item, translationService);
}

/// <summary>
/// View model of a toggle row; exposes the item typed as <see cref="ISettingsToggleItem"/> for the switch binding.
/// </summary>
public class SettingsToggleItemViewModel : SettingsItemViewModel
{
    /// <summary>
    /// Creates the row view model.
    /// </summary>
    public SettingsToggleItemViewModel(ISettingsToggleItem item, ITranslationService translationService)
        : base(item, translationService)
    {
        ToggleItem = item;
    }

    /// <summary>
    /// The wrapped toggle row.
    /// </summary>
    public ISettingsToggleItem ToggleItem { get; }
}
