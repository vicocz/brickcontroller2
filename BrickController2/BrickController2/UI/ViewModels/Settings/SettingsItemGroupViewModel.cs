// One group (header plus rows) of the settings page, built by the view model from ISettingsItem.GroupId.
using BrickController2.UI.Services.Settings;
using BrickController2.UI.Services.Translation;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace BrickController2.UI.ViewModels.Settings;

/// <summary>
/// Rows of the settings page that share the same <see cref="ISettingsItem.GroupId"/>, shown under one header.
/// </summary>
public class SettingsItemGroupViewModel : INotifyPropertyChanged
{
    private readonly ITranslationService _translationService;

    /// <summary>
    /// Creates the group.
    /// </summary>
    /// <param name="id">The shared <see cref="ISettingsItem.GroupId"/>; also the translation key of the header.</param>
    /// <param name="items">Rows of the group in display order.</param>
    /// <param name="translationService">Resolves the header text.</param>
    public SettingsItemGroupViewModel(string id, IReadOnlyList<SettingsItemViewModel> items, ITranslationService translationService)
    {
        Id = id;
        Items = items;
        _translationService = translationService;

        // the header follows the visibility of the rows
        foreach (var item in items)
        {
            item.Item.PropertyChanged += OnItemPropertyChanged;
        }
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// The group id shared by all rows.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Translated header text.
    /// </summary>
    public string Title => _translationService.Translate(Id);

    /// <summary>
    /// Rows of the group in display order.
    /// </summary>
    public IReadOnlyList<SettingsItemViewModel> Items { get; }

    /// <summary>
    /// Whether the group (header included) is shown: only if at least one row is visible.
    /// </summary>
    public bool IsVisible => Items.Any(i => i.Item.IsVisible);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ISettingsItem.IsVisible))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        }
    }
}
