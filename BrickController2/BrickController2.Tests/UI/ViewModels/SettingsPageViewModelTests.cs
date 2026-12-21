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
    {
        var translationService = new Mock<ITranslationService>();
        translationService.Setup(t => t.Translate(It.IsAny<string>())).Returns<string>(key => $"T:{key}");
        return new(Mock.Of<INavigationService>(), translationService.Object, items);
    }

    private static Mock<ISettingsItem> Item(string title, int? order = null, string? groupId = null, bool isVisible = true)
    {
        var item = new Mock<ISettingsItem>();
        item.SetupGet(i => i.TitleKey).Returns(title);
        // Moq does not call default interface members, so the defaults are set up explicitly
        item.SetupGet(i => i.Order).Returns(order ?? 100);
        item.SetupGet(i => i.GroupId).Returns(groupId ?? SettingsGroupIds.General);
        item.SetupGet(i => i.IsVisible).Returns(isVisible);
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
}
