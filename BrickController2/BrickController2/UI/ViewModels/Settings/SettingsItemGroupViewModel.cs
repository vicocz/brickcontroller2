// One group (header plus rows) of the settings page, built by the view model from ISettingsItem.GroupId.
using BrickController2.UI.Services.Settings;
using BrickController2.UI.Services.Translation;
using Microsoft.Maui.Controls;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;

namespace BrickController2.UI.ViewModels.Settings;

/// <summary>
/// Rows of the settings page that share the same <see cref="ISettingsItem.GroupId"/>, shown under one header.
/// The group can be expanded and collapsed by tapping its header; it always starts collapsed (the state is never persisted,
/// every settings page instance builds new groups).
/// </summary>
public class SettingsItemGroupViewModel : INotifyPropertyChanged
{
    /// <summary>
    /// Chevron shown in the header of a collapsed group.
    /// </summary>
    public const string CollapsedChevron = "\u25B8";

    /// <summary>
    /// Chevron shown in the header of an expanded group.
    /// </summary>
    public const string ExpandedChevron = "\u25BE";

    private readonly ITranslationService _translationService;
    private readonly ISettingsGroupSummary? _summary;
    private bool _isExpanded;
    private bool _isAdvancedExpanded;

    /// <summary>
    /// Creates the group.
    /// </summary>
    /// <param name="id">The shared <see cref="ISettingsItem.GroupId"/>; also the translation key of the header.</param>
    /// <param name="items">Rows of the group in display order; rows with <see cref="ISettingsItem.IsAdvanced"/> go to <see cref="AdvancedItems"/>.</param>
    /// <param name="translationService">Resolves the header text.</param>
    /// <param name="summary">Supplies the summary line of the collapsed group; <c>null</c> for a group without summary.</param>
    public SettingsItemGroupViewModel(
        string id,
        IReadOnlyList<SettingsItemViewModel> items,
        ITranslationService translationService,
        ISettingsGroupSummary? summary = null)
    {
        Id = id;
        // the "Advanced" sub-area keeps the relative order of its rows
        Items = items.Where(i => !i.Item.IsAdvanced).ToList();
        AdvancedItems = items.Where(i => i.Item.IsAdvanced).ToList();
        _translationService = translationService;
        _summary = summary;

        // the summary line follows the provider
        if (_summary != null)
        {
            _summary.PropertyChanged += OnSummaryPropertyChanged;
        }

        // the header follows the visibility of the rows
        foreach (var item in items)
        {
            item.Item.PropertyChanged += OnItemPropertyChanged;
        }

        // Plain commands on purpose: the toggles are synchronous, and a SafeCommand disables itself while running and raises
        // CanExecuteChanged, which makes the focused header button lose the keyboard focus (WinUI moves it to the back button).
        ToggleExpandedCommand = new Command(() => IsExpanded = !IsExpanded);
        ToggleAdvancedCommand = new Command(() => IsAdvancedExpanded = !IsAdvancedExpanded);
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
    /// Rows of the main part of the group in display order (without the advanced rows).
    /// </summary>
    public IReadOnlyList<SettingsItemViewModel> Items { get; }

    /// <summary>
    /// Rows of the "Advanced" sub-area (rows with <see cref="ISettingsItem.IsAdvanced"/>) in display order.
    /// </summary>
    public IReadOnlyList<SettingsItemViewModel> AdvancedItems { get; }

    /// <summary>
    /// Whether the group (header included) is shown: only if at least one row, advanced or not, is visible.
    /// </summary>
    public bool IsVisible => Items.Any(i => i.Item.IsVisible) || HasAdvancedItems;

    /// <summary>
    /// Whether the "Advanced" sub-area is offered: only if at least one advanced row is visible.
    /// </summary>
    public bool HasAdvancedItems => AdvancedItems.Any(i => i.Item.IsVisible);

    /// <summary>
    /// Whether the rows of the "Advanced" sub-area are shown; <c>false</c> (collapsed) until the user taps its header.
    /// Only relevant while the group itself is expanded.
    /// </summary>
    public bool IsAdvancedExpanded
    {
        get => _isAdvancedExpanded;
        set
        {
            if (_isAdvancedExpanded == value)
            {
                return;
            }

            _isAdvancedExpanded = value;
            RaisePropertyChanged(nameof(IsAdvancedExpanded));
            RaisePropertyChanged(nameof(AdvancedTitle));
            RaisePropertyChanged(nameof(AdvancedHint));
        }
    }

    /// <summary>
    /// Translated header of the "Advanced" sub-area including its chevron.
    /// </summary>
    public string AdvancedTitle => $"{AdvancedDescription} {(IsAdvancedExpanded ? ExpandedChevron : CollapsedChevron)}";

    /// <summary>
    /// Translated accessibility description of the "Advanced" header: the title without the chevron glyph.
    /// </summary>
    public string AdvancedDescription => _translationService.Translate("Advanced");

    /// <summary>
    /// Translated accessibility hint of the "Advanced" header: what activating it does in the current state.
    /// </summary>
    public string AdvancedHint => _translationService.Translate(IsAdvancedExpanded ? "CollapseGroup" : "ExpandGroup");

    /// <summary>
    /// Expands or collapses the "Advanced" sub-area (bound to the tap on its header).
    /// </summary>
    public ICommand ToggleAdvancedCommand { get; }

    /// <summary>
    /// Whether the rows of the group are shown; <c>false</c> (collapsed) until the user taps the header.
    /// </summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
            {
                return;
            }

            _isExpanded = value;
            // the chevron always follows the state
            RaisePropertyChanged(nameof(IsExpanded));
            RaisePropertyChanged(nameof(ChevronText));
            RaisePropertyChanged(nameof(HeaderHint));
            // the summary is only shown while collapsed; it is re-read on every state change, so a provider that cannot raise
            // PropertyChanged (e.g. it reads services without change events) still shows the current text after a row was edited
            RaisePropertyChanged(nameof(Summary));
            RaisePropertyChanged(nameof(HasSummary));
            RaisePropertyChanged(nameof(ShowSummary));
        }
    }

    /// <summary>
    /// The one-line summary of the group (empty if the group has no summary provider or the provider has nothing to say).
    /// </summary>
    public string Summary => _summary?.Summary ?? string.Empty;

    /// <summary>
    /// Whether there is a summary text at all.
    /// </summary>
    public bool HasSummary => Summary.Length > 0;

    /// <summary>
    /// Whether the summary line is shown: only below the header of a collapsed group, and only if it has a text.
    /// </summary>
    public bool ShowSummary => !IsExpanded && HasSummary;

    /// <summary>
    /// Chevron of the header: right pointing while collapsed, down pointing while expanded.
    /// </summary>
    public string ChevronText => IsExpanded ? ExpandedChevron : CollapsedChevron;

    /// <summary>
    /// Translated accessibility hint of the header: what a tap does in the current state.
    /// </summary>
    public string HeaderHint => _translationService.Translate(IsExpanded ? "CollapseGroup" : "ExpandGroup");

    /// <summary>
    /// Expands the group if it is collapsed and collapses it otherwise (bound to the tap on the header).
    /// </summary>
    public ICommand ToggleExpandedCommand { get; }

    private void RaisePropertyChanged(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void OnSummaryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ISettingsGroupSummary.Summary))
        {
            RaisePropertyChanged(nameof(Summary));
            RaisePropertyChanged(nameof(HasSummary));
            RaisePropertyChanged(nameof(ShowSummary));
        }
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ISettingsItem.IsVisible))
        {
            RaisePropertyChanged(nameof(IsVisible));
            RaisePropertyChanged(nameof(HasAdvancedItems));
        }
    }
}
