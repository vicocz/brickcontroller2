// One group (header plus rows) of the settings page, built by the view model from ISettingsItem.GroupId.
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace BrickController2.UI.Services.Settings;

/// <summary>
/// Rows of the settings page that share the same <see cref="ISettingsItem.GroupId"/>, shown under one header.
/// </summary>
public class SettingsGroup : INotifyPropertyChanged
{
    /// <summary>
    /// Creates the group.
    /// </summary>
    /// <param name="id">The shared <see cref="ISettingsItem.GroupId"/>.</param>
    /// <param name="title">Already translated header text.</param>
    /// <param name="items">Rows of the group in display order.</param>
    public SettingsGroup(string id, string title, IReadOnlyList<ISettingsItem> items)
    {
        Id = id;
        Title = title;
        Items = items;

        // the header follows the visibility of the rows
        foreach (var item in items)
        {
            item.PropertyChanged += OnItemPropertyChanged;
        }
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// The group id shared by all rows.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Header text.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Rows of the group in display order.
    /// </summary>
    public IReadOnlyList<ISettingsItem> Items { get; }

    /// <summary>
    /// Whether the group (header included) is shown: only if at least one row is visible.
    /// </summary>
    public bool IsVisible => Items.Any(i => i.IsVisible);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ISettingsItem.IsVisible))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        }
    }
}
