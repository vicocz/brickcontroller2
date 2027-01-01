// Generic model of one row of the settings page. The built-in rows (theme, language, orientation sensor)
// and rows contributed by a platform project all use this contract, so the page needs no hard-coded rows.
using System.ComponentModel;
using System.Windows.Input;

namespace BrickController2.UI.Services.Settings;

/// <summary>
/// One row of the settings page (picker style: label, button and optional status line).
/// Platforms may register further implementations in Autofac; platforms that register none show nothing extra.
/// </summary>
public interface ISettingsItem : INotifyPropertyChanged
{
    /// <summary>
    /// Translation key of the label shown in the left column; translated by the view model when displayed.
    /// </summary>
    string TitleKey { get; }

    /// <summary>
    /// Text of the picker button shown in the right column.
    /// </summary>
    string Value { get; }

    /// <summary>
    /// Small status line below the row; may be empty (the line is then hidden).
    /// </summary>
    string Status { get; }

    /// <summary>
    /// Executed when the button is pressed (typically opens a selection dialog).
    /// </summary>
    ICommand Command { get; }

    /// <summary>
    /// Whether the row (including its divider) is shown. Defaults to visible so existing implementations keep working.
    /// </summary>
    bool IsVisible => true;

    /// <summary>
    /// Id of the group the row belongs to; rows with the same id are shown together under one header.
    /// The id doubles as translation key of the header text (untranslated ids are shown as they are).
    /// Defaults to <see cref="SettingsGroupIds.General"/>.
    /// </summary>
    string GroupId => SettingsGroupIds.General;

    /// <summary>
    /// Sort key of the row within its group (ascending, ties keep registration order).
    /// The built-in rows use 0 (theme), 10 (language) and 20 (orientation sensor); the default of 100 places platform rows
    /// after built-in rows in the same group. Groups are positioned by their lowest row order, as described below.
    /// </summary>
    /// <remarks>
    /// The order also determines the position of the groups, as there is no separate group order:
    /// all rows are sorted by <see cref="Order"/> first, then grouped by <see cref="GroupId"/>, and the groups keep
    /// the order of their first row. So a group is placed by the lowest <see cref="Order"/> of its rows
    /// (e.g. <see cref="SettingsGroupIds.General"/> with 0 before <see cref="SettingsGroupIds.Input"/> with 20).
    /// A row with a new <see cref="GroupId"/> and <c>Order = 15</c> therefore creates a group between these two;
    /// lowering the order of a single row can move its whole group to the front.
    /// </remarks>
    int Order => 100;

    /// <summary>
    /// Whether the row is rarely used or risky: such rows are shown in the collapsed "Advanced" sub-area at the end of their group
    /// instead of the main part of the group. Defaults to <c>false</c> so existing implementations keep working.
    /// </summary>
    bool IsAdvanced => false;

    /// <summary>
    /// Called when the settings page appeared: subscribe to platform events and refresh.
    /// </summary>
    void Attach();

    /// <summary>
    /// Called when the settings page disappeared: unsubscribe and cancel open dialogs.
    /// </summary>
    void Detach();
}
