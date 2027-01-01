using BrickController2.UI.Commands;
using BrickController2.UI.Services.Help;
using BrickController2.UI.Services.Navigation;
using BrickController2.UI.Services.Translation;
using System.Windows.Input;

namespace BrickController2.UI.ViewModels;

public class MorePageViewModel : PageViewModelBase
{
    public MorePageViewModel(
        INavigationService navigationService,
        ITranslationService translationService)
        : base(navigationService, translationService)
    {
        MoreAboutCommand = new SafeCommand(() => NavigationService.NavigateToAsync<AboutPageViewModel>());
        MoreSettingsCommand = new SafeCommand(() => NavigationService.NavigateToAsync<SettingsPageViewModel>());
        MoreInputTesterCommand = new SafeCommand(() => NavigationService.NavigateToAsync<InputDeviceTesterPageViewModel>());
        MoreHelpCommand = new SafeCommand(
            () => NavigationService.NavigateToAsync<HelpPageViewModel>(
                new NavigationParameters(("topic", HelpTopic.Home))));
    }

    public ICommand MoreAboutCommand { get; }
    public ICommand MoreSettingsCommand { get; }
    public ICommand MoreInputTesterCommand { get; }
    public ICommand MoreHelpCommand { get; }

    public override string? RootKey => RootKeys.More;
}
