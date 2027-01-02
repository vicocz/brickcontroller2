// Unit tests for the settings page view model: it only orders, attaches and detaches the injected rows.
using BrickController2.UI.Services.Navigation;
using BrickController2.UI.Services.Settings;
using BrickController2.UI.Services.Translation;
using BrickController2.UI.ViewModels;
using BrickController2.UI.ViewModels.Settings;
using FluentAssertions;
using Moq;
using System.Linq;
using Xunit;

namespace BrickController2.Tests.UI.ViewModels;

public class SettingsPageViewModelTests
{
    private static SettingsPageViewModel CreateViewModel(params ISettingsItem[] items)
        => CreateViewModel(items, []);

    private static SettingsPageViewModel CreateViewModel(ISettingsItem[] items, ISettingsGroupSummary[] summaries)
    {
        var translationService = new Mock<ITranslationService>();
        translationService.Setup(t => t.Translate(It.IsAny<string>())).Returns<string>(key => $"T:{key}");
        return new(Mock.Of<INavigationService>(), translationService.Object, items, summaries);
    }

    private static Mock<ISettingsGroupSummary> Summary(string groupId, string text)
    {
        var summary = new Mock<ISettingsGroupSummary>();
        summary.SetupGet(s => s.GroupId).Returns(groupId);
        summary.SetupGet(s => s.Summary).Returns(text);
        return summary;
    }

    private static Mock<ISettingsItem> Item(string title, int? order = null, string? groupId = null, bool isVisible = true, bool isAdvanced = false)
    {
        var item = new Mock<ISettingsItem>();
        item.SetupGet(i => i.TitleKey).Returns(title);
        // Moq does not call default interface members, so the defaults are set up explicitly
        item.SetupGet(i => i.Order).Returns(order ?? 100);
        item.SetupGet(i => i.GroupId).Returns(groupId ?? SettingsGroupIds.General);
        item.SetupGet(i => i.IsVisible).Returns(isVisible);
        item.SetupGet(i => i.IsAdvanced).Returns(isAdvanced);
        return item;
    }

    [Fact]
    public void SettingsItems_AreSortedByOrderRegardlessOfRegistrationOrder()
    {
        // platform row registered first (platform modules are loaded before the UI module)
        var viewModel = CreateViewModel(Item("Platform").Object, Item("Orientation", 20).Object, Item("Theme", 0).Object, Item("Language", 10).Object);

        viewModel.SettingsItems.Select(i => i.TitleKey).Should().Equal("Theme", "Language", "Orientation", "Platform");
    }

    [Fact]
    public void SettingsItems_WithEqualOrder_KeepRegistrationOrder()
    {
        var viewModel = CreateViewModel(Item("A").Object, Item("B").Object);

        viewModel.SettingsItems.Select(i => i.TitleKey).Should().Equal("A", "B");
    }

    [Fact]
    public void SettingsItems_WithoutItems_IsEmpty()
    {
        CreateViewModel().SettingsItems.Should().BeEmpty();
    }

    [Fact]
    public void OnAppearingAndDisappearing_AttachAndDetachAllItems()
    {
        var first = Item("A");
        var second = Item("B");
        var viewModel = CreateViewModel(first.Object, second.Object);

        viewModel.OnAppearing();
        first.Verify(i => i.Attach(), Times.Once);
        second.Verify(i => i.Attach(), Times.Once);
        first.Verify(i => i.Detach(), Times.Never);

        viewModel.OnDisappearing();
        first.Verify(i => i.Detach(), Times.Once);
        second.Verify(i => i.Detach(), Times.Once);
    }

    [Fact]
    public void SettingsGroups_GroupItemsByGroupId_OrderedByLowestItemOrder()
    {
        var viewModel = CreateViewModel(
            Item("Platform", 5, "Platform").Object,
            Item("Orientation", 20, SettingsGroupIds.Input).Object,
            Item("Theme", 0).Object,
            Item("Language", 10).Object,
            Item("PlatformGeneral", 100).Object);

        viewModel.SettingsGroups.Select(g => g.Id).Should().Equal(SettingsGroupIds.General, "Platform", SettingsGroupIds.Input);
        viewModel.SettingsGroups[0].Items.Select(i => i.Item.TitleKey).Should().Equal("Theme", "Language", "PlatformGeneral");
        viewModel.SettingsGroups[1].Items.Select(i => i.Item.TitleKey).Should().Equal("Platform");
        viewModel.SettingsGroups[2].Items.Select(i => i.Item.TitleKey).Should().Equal("Orientation");
    }

    [Fact]
    public void SettingsGroups_TitleIsTranslatedGroupId()
    {
        var viewModel = CreateViewModel(Item("Orientation", 20, SettingsGroupIds.Input).Object);

        viewModel.SettingsGroups.Single().Title.Should().Be($"T:{SettingsGroupIds.Input}");
    }

    [Fact]
    public void SettingsGroups_ItemTitleIsTranslatedTitleKey()
    {
        var viewModel = CreateViewModel(Item("Theme", 0).Object);

        viewModel.SettingsGroups.Single().Items.Single().Title.Should().Be("T:Theme");
    }

    [Fact]
    public void SettingsGroups_ToggleItemsGetToggleViewModel()
    {
        var toggle = new Mock<ISettingsToggleItem>();
        toggle.SetupGet(i => i.TitleKey).Returns("Orientation");
        toggle.SetupGet(i => i.Order).Returns(20);
        toggle.SetupGet(i => i.GroupId).Returns(SettingsGroupIds.General);
        var viewModel = CreateViewModel(Item("Theme", 0).Object, toggle.Object);

        var items = viewModel.SettingsGroups.Single().Items;
        items[0].Should().NotBeOfType<SettingsToggleItemViewModel>();
        items[1].Should().BeOfType<SettingsToggleItemViewModel>().Which.ToggleItem.Should().BeSameAs(toggle.Object);
    }

    [Fact]
    public void SettingsGroup_IsVisible_OnlyIfAnyItemIsVisible()
    {
        var viewModel = CreateViewModel(
            Item("Theme", 0).Object,
            Item("Orientation", 20, SettingsGroupIds.Input, isVisible: false).Object);

        viewModel.SettingsGroups.Single(g => g.Id == SettingsGroupIds.General).IsVisible.Should().BeTrue();
        viewModel.SettingsGroups.Single(g => g.Id == SettingsGroupIds.Input).IsVisible.Should().BeFalse();
    }

    [Fact]
    public void SettingsGroup_RaisesIsVisibleChanged_WhenItemVisibilityChanges()
    {
        var item = Item("Orientation", 20, SettingsGroupIds.Input);
        var group = CreateViewModel(item.Object).SettingsGroups.Single();
        using var monitor = group.Monitor();

        item.Raise(i => i.PropertyChanged += null, item.Object, new System.ComponentModel.PropertyChangedEventArgs(nameof(ISettingsItem.IsVisible)));

        monitor.Should().RaisePropertyChangeFor(g => g.IsVisible);
    }

    [Fact]
    public void SettingsGroups_StartCollapsed_IncludingGeneral()
    {
        var viewModel = CreateViewModel(Item("Theme", 0).Object, Item("Orientation", 20, SettingsGroupIds.Input).Object);

        viewModel.SettingsGroups.Should().HaveCount(2).And.OnlyContain(g => !g.IsExpanded && g.ChevronText == SettingsItemGroupViewModel.CollapsedChevron);
    }

    [Fact]
    public void ToggleExpandedCommand_FlipsTheStateAndRaisesChevronChanges()
    {
        var group = CreateViewModel(Item("Theme", 0).Object).SettingsGroups.Single();
        using var monitor = group.Monitor();

        group.ToggleExpandedCommand.Execute(null);

        group.IsExpanded.Should().BeTrue();
        group.ChevronText.Should().Be(SettingsItemGroupViewModel.ExpandedChevron);
        monitor.Should().RaisePropertyChangeFor(g => g.IsExpanded);
        monitor.Should().RaisePropertyChangeFor(g => g.ChevronText);

        group.ToggleExpandedCommand.Execute(null);

        group.IsExpanded.Should().BeFalse();
        group.ChevronText.Should().Be(SettingsItemGroupViewModel.CollapsedChevron);
    }

    [Fact]
    public void ToggleCommands_NeverRaiseCanExecuteChanged_AndStayExecutable()
    {
        var group = CreateViewModel(Item("Theme", 0).Object, Item("Trace", 5, isAdvanced: true).Object).SettingsGroups.Single();

        foreach (var command in new[] { group.ToggleExpandedCommand, group.ToggleAdvancedCommand })
        {
            var canExecuteChangedCount = 0;
            var disabledWhileRunning = false;
            command.CanExecuteChanged += (_, _) => canExecuteChangedCount++;
            // the state changes while the command runs: the command must still be executable at that moment
            group.PropertyChanged += (_, _) => disabledWhileRunning |= !command.CanExecute(null);

            command.CanExecute(null).Should().BeTrue();
            command.Execute(null);
            command.Execute(null);

            canExecuteChangedCount.Should().Be(0);
            disabledWhileRunning.Should().BeFalse();
            command.CanExecute(null).Should().BeTrue();
        }
    }

    [Fact]
    public void SettingsGroups_AreCollapsedAgain_ForEveryNewPageInstance()
    {
        var item = Item("Theme", 0).Object;
        var first = CreateViewModel(item).SettingsGroups.Single();
        first.IsExpanded = true;

        // the expand state is not persisted: a new page (view model) builds new, collapsed groups
        CreateViewModel(item).SettingsGroups.Single().IsExpanded.Should().BeFalse();
    }

    [Fact]
    public void Summary_IsEmptyWithoutProvider()
    {
        var group = CreateViewModel(Item("Theme", 0).Object).SettingsGroups.Single();

        group.Summary.Should().BeEmpty();
        group.HasSummary.Should().BeFalse();
        group.ShowSummary.Should().BeFalse();
    }

    [Fact]
    public void Summary_ComesFromTheProviderOfTheSameGroup_AndIsShownOnlyWhileCollapsed()
    {
        var viewModel = CreateViewModel(
            [Item("Theme", 0).Object, Item("Orientation", 20, SettingsGroupIds.Input).Object],
            [Summary(SettingsGroupIds.General, "Light").Object]);
        var general = viewModel.SettingsGroups.Single(g => g.Id == SettingsGroupIds.General);
        var input = viewModel.SettingsGroups.Single(g => g.Id == SettingsGroupIds.Input);

        general.Summary.Should().Be("Light");
        general.HasSummary.Should().BeTrue();
        general.ShowSummary.Should().BeTrue();
        input.ShowSummary.Should().BeFalse();

        general.IsExpanded = true;
        general.ShowSummary.Should().BeFalse();
        general.Summary.Should().Be("Light");
    }

    [Fact]
    public void Summary_FollowsTheProvider_AndEmptyTextHidesTheLine()
    {
        var summary = Summary(SettingsGroupIds.General, "Light");
        var group = CreateViewModel([Item("Theme", 0).Object], [summary.Object]).SettingsGroups.Single();
        using var monitor = group.Monitor();

        summary.SetupGet(s => s.Summary).Returns(string.Empty);
        summary.Raise(s => s.PropertyChanged += null, summary.Object, new System.ComponentModel.PropertyChangedEventArgs(nameof(ISettingsGroupSummary.Summary)));

        group.Summary.Should().BeEmpty();
        group.ShowSummary.Should().BeFalse();
        monitor.Should().RaisePropertyChangeFor(g => g.Summary);
        monitor.Should().RaisePropertyChangeFor(g => g.ShowSummary);
    }

    [Fact]
    public void OnAppearingAndDisappearing_AttachAndDetachTheSummaries()
    {
        var summary = Summary(SettingsGroupIds.General, "Light");
        var viewModel = CreateViewModel([Item("Theme", 0).Object], [summary.Object]);

        viewModel.OnAppearing();
        summary.Verify(s => s.Attach(), Times.Once);
        viewModel.OnDisappearing();
        summary.Verify(s => s.Detach(), Times.Once);
    }

    [Fact]
    public void AdvancedRows_AreSplitOutOfItems_AndKeepTheirOrder()
    {
        var group = CreateViewModel(
            Item("Theme", 0).Object,
            Item("Trace", 5, isAdvanced: true).Object,
            Item("Language", 10).Object,
            Item("Raw", 15, isAdvanced: true).Object).SettingsGroups.Single();

        group.Items.Select(i => i.Item.TitleKey).Should().Equal("Theme", "Language");
        group.AdvancedItems.Select(i => i.Item.TitleKey).Should().Equal("Trace", "Raw");
        group.HasAdvancedItems.Should().BeTrue();
    }

    [Fact]
    public void AdvancedArea_StartsCollapsed_AndToggles()
    {
        var group = CreateViewModel(Item("Theme", 0).Object, Item("Trace", 5, isAdvanced: true).Object).SettingsGroups.Single();
        using var monitor = group.Monitor();

        group.IsAdvancedExpanded.Should().BeFalse();
        group.AdvancedTitle.Should().Be($"T:Advanced {SettingsItemGroupViewModel.CollapsedChevron}");

        group.ToggleAdvancedCommand.Execute(null);

        group.IsAdvancedExpanded.Should().BeTrue();
        group.AdvancedTitle.Should().Be($"T:Advanced {SettingsItemGroupViewModel.ExpandedChevron}");
        monitor.Should().RaisePropertyChangeFor(g => g.IsAdvancedExpanded);
        monitor.Should().RaisePropertyChangeFor(g => g.AdvancedTitle);
        monitor.Should().RaisePropertyChangeFor(g => g.AdvancedHint);
        // the advanced area has its own state, the group stays collapsed
        group.IsExpanded.Should().BeFalse();
    }

    [Fact]
    public void HasAdvancedItems_IsFalseWithoutAdvancedRows_OrWhenAllAreHidden()
    {
        CreateViewModel(Item("Theme", 0).Object).SettingsGroups.Single().HasAdvancedItems.Should().BeFalse();

        var hidden = Item("Trace", 5, isAdvanced: true, isVisible: false);
        var group = CreateViewModel(Item("Theme", 0).Object, hidden.Object).SettingsGroups.Single();
        group.HasAdvancedItems.Should().BeFalse();

        // the row becomes visible (e.g. its master toggle was switched on)
        hidden.SetupGet(i => i.IsVisible).Returns(true);
        using var monitor = group.Monitor();
        hidden.Raise(i => i.PropertyChanged += null, hidden.Object, new System.ComponentModel.PropertyChangedEventArgs(nameof(ISettingsItem.IsVisible)));

        group.HasAdvancedItems.Should().BeTrue();
        monitor.Should().RaisePropertyChangeFor(g => g.HasAdvancedItems);
    }

    [Fact]
    public void SettingsGroup_IsVisible_AlsoForAGroupWithOnlyVisibleAdvancedRows()
    {
        var group = CreateViewModel(
            Item("Theme", 0, isVisible: false).Object,
            Item("Trace", 5, isAdvanced: true).Object).SettingsGroups.Single();

        group.IsVisible.Should().BeTrue();
    }

    [Fact]
    public void Summary_IsReReadWhenTheGroupIsCollapsedAgain()
    {
        var text = "Light";
        var summary = new Mock<ISettingsGroupSummary>();
        summary.SetupGet(s => s.GroupId).Returns(SettingsGroupIds.General);
        // a provider without change events: it only returns the current text when asked
        summary.SetupGet(s => s.Summary).Returns(() => text);
        var group = CreateViewModel([Item("Theme", 0).Object], [summary.Object]).SettingsGroups.Single();
        group.IsExpanded = true;
        text = "Dark";
        using var monitor = group.Monitor();

        group.IsExpanded = false;

        monitor.Should().RaisePropertyChangeFor(g => g.Summary);
        group.Summary.Should().Be("Dark");
    }

    [Fact]
    public void HeaderHint_DescribesWhatATapDoes()
    {
        var group = CreateViewModel(Item("Theme", 0).Object).SettingsGroups.Single();
        using var monitor = group.Monitor();

        group.HeaderHint.Should().Be("T:ExpandGroup");
        group.IsExpanded = true;

        group.HeaderHint.Should().Be("T:CollapseGroup");
        monitor.Should().RaisePropertyChangeFor(g => g.HeaderHint);
    }

    [Fact]
    public void AdvancedHeader_HasChevronFreeDescription_AndHintFollowingTheState()
    {
        var group = CreateViewModel(Item("Theme", 0).Object, Item("Trace", 5, isAdvanced: true).Object).SettingsGroups.Single();

        group.AdvancedDescription.Should().Be("T:Advanced");
        group.AdvancedHint.Should().Be("T:ExpandGroup");

        group.IsAdvancedExpanded = true;

        group.AdvancedHint.Should().Be("T:CollapseGroup");
    }
}
