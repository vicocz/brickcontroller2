using BrickController2.UI.Services.Navigation;
using BrickController2.UI.Services.Settings;
using BrickController2.UI.Services.Translation;
using BrickController2.UI.ViewModels.Settings;
using System.Collections.Generic;
using System.Linq;

namespace BrickController2.UI.ViewModels
{
    /// <summary>
    /// View model of the settings page. It only renders the rows it receives as <see cref="ISettingsItem"/>
    /// (built-in rows and platform rows, all registered in Autofac), grouped by <see cref="ISettingsItem.GroupId"/>,
    /// and attaches/detaches them with the page.
    /// </summary>
    public class SettingsPageViewModel : PageViewModelBase
    {
        public SettingsPageViewModel(
            INavigationService navigationService,
            ITranslationService translationService,
            IEnumerable<ISettingsItem> settingsItems,
            IEnumerable<ISettingsGroupSummary>? groupSummaries = null) :
            base(navigationService, translationService)
        {
            // at most one summary per group (the first registered one wins); none is fine
            GroupSummaries = (groupSummaries ?? []).GroupBy(s => s.GroupId).Select(g => g.First()).ToList();

            // OrderBy is stable: rows with equal Order keep their registration order
            SettingsItems = settingsItems.OrderBy(i => i.Order).ToList();

            // GroupBy keeps the order of first occurrence, so groups are ordered by their lowest row order
            SettingsGroups = SettingsItems
                .GroupBy(i => i.GroupId)
                .Select(g => new SettingsItemGroupViewModel(
                    g.Key,
                    g.Select(i => SettingsItemViewModel.Create(i, translationService)).ToList(),
                    translationService,
                    GroupSummaries.FirstOrDefault(s => s.GroupId == g.Key)))
                .ToList();
        }

        /// <summary>
        /// All rows of the settings page in display order (ascending <see cref="ISettingsItem.Order"/>).
        /// </summary>
        public IReadOnlyList<ISettingsItem> SettingsItems { get; }

        /// <summary>
        /// The summary providers of the groups (one per group id at most).
        /// </summary>
        public IReadOnlyList<ISettingsGroupSummary> GroupSummaries { get; }

        /// <summary>
        /// The rows grouped by <see cref="ISettingsItem.GroupId"/>, as shown on the page (header per group).
        /// </summary>
        public IReadOnlyList<SettingsItemGroupViewModel> SettingsGroups { get; }

        public override void OnAppearing()
        {
            base.OnAppearing();
            foreach (var item in SettingsItems)
            {
                item.Attach();
            }
            foreach (var summary in GroupSummaries)
            {
                summary.Attach();
            }
        }

        public override void OnDisappearing()
        {
            foreach (var item in SettingsItems)
            {
                item.Detach();
            }
            foreach (var summary in GroupSummaries)
            {
                summary.Detach();
            }
            base.OnDisappearing();
        }
    }
}
