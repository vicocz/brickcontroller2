// Contract of the one-line summary that the settings page shows below the header of a collapsed group.
using System.ComponentModel;

namespace BrickController2.UI.Services.Settings;

/// <summary>
/// Supplies the grey one-line summary of one settings group (e.g. "Light · English"), shown below the group header while
/// the group is collapsed. Implementations are registered in Autofac with
/// <see cref="Extensions.ContainerBuilderExtensions.RegisterSettingsGroupSummary{TSummary}"/>; groups without a
/// registered summary show no summary line.
/// </summary>
public interface ISettingsGroupSummary : INotifyPropertyChanged
{
    /// <summary>
    /// Id of the group this summary belongs to; the same value as <see cref="ISettingsItem.GroupId"/> of its rows.
    /// </summary>
    string GroupId { get; }

    /// <summary>
    /// The summary text; an empty string hides the summary line.
    /// Raise <see cref="INotifyPropertyChanged.PropertyChanged"/> for this property whenever the text changes.
    /// </summary>
    string Summary { get; }

    /// <summary>
    /// Called when the settings page appeared: subscribe to the services the summary depends on.
    /// </summary>
    void Attach();

    /// <summary>
    /// Called when the settings page disappeared: unsubscribe again.
    /// </summary>
    void Detach();
}
