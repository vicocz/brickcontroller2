// Unit tests for the settings button of the creation list page: it is disabled while a dialog is open and has to be
// enabled again as soon as the dialogs are closed, whatever way the page's loading and permission flow ended.
using BrickController2.BusinessLogic;
using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;
using BrickController2.PlatformServices.Permission;
using BrickController2.PlatformServices.SharedFileStorage;
using BrickController2.UI.Commands;
using BrickController2.UI.Services.Dialog;
using BrickController2.UI.Services.Navigation;
using BrickController2.UI.Services.Translation;
using BrickController2.UI.ViewModels;
using FluentAssertions;
using Microsoft.Maui.ApplicationModel;
using Moq;
using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Xunit;

namespace BrickController2.Tests.UI.ViewModels;

public class CreationListPageViewModelTests
{
    private readonly Mock<IDialogService> _dialogServiceMock = new();
    private readonly Mock<ICreationManager> _creationManagerMock = new();
    private readonly Mock<IDeviceManager> _deviceManagerMock = new();
    private readonly Mock<IBluetoothPermission> _bluetoothPermissionMock = new();
    private readonly Mock<ICameraPermission> _cameraPermissionMock = new();
    private readonly Mock<IReadWriteExternalStoragePermission> _storagePermissionMock = new();

    // state of the fake dialog layer: true while a dialog is visible
    private bool _isDialogOpen;

    private readonly CreationListPageViewModel _viewModel;
    private readonly FakeToolbarButton _toolbar;

    public CreationListPageViewModelTests()
    {
        var translationService = new Mock<ITranslationService>();
        translationService.Setup(t => t.Translate(It.IsAny<string>())).Returns<string>(key => key);
        _dialogServiceMock.SetupGet(d => d.IsDialogOpen).Returns(() => _isDialogOpen);
        _creationManagerMock.SetupGet(c => c.Creations).Returns(new ObservableCollection<Creation>());
        _bluetoothPermissionMock.Setup(p => p.CheckStatusAsync()).ReturnsAsync(PermissionStatus.Granted);
        var sharedStorage = new Mock<ISharedFileStorageService>();

        _viewModel = new CreationListPageViewModel(
            Mock.Of<INavigationService>(),
            translationService.Object,
            _creationManagerMock.Object,
            _deviceManagerMock.Object,
            Mock.Of<IPlayLogic>(),
            _dialogServiceMock.Object,
            sharedStorage.Object,
            Mock.Of<ICommandFactory<Creation>>(),
            _bluetoothPermissionMock.Object,
            _cameraPermissionMock.Object,
            _storagePermissionMock.Object);
        _toolbar = new FakeToolbarButton(_viewModel.OpenSettingsPageCommand);
    }

    /// <summary>
    /// Makes the progress dialog behave like the real one: it is visible while the action runs and the page's settings
    /// button is queried (and so cached by the toolbar) in that time.
    /// </summary>
    private void SetupProgressDialog(Func<Task>? whileOpen = null)
    {
        _dialogServiceMock
            .Setup(d => d.ShowProgressDialogAsync(It.IsAny<bool>(), It.IsAny<Func<IProgressDialog, CancellationToken, Task>>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns<bool, Func<IProgressDialog, CancellationToken, Task>, string, string?, string?, CancellationToken>(async (_, action, _, _, _, token) =>
            {
                _isDialogOpen = true;
                try
                {
                    _toolbar.Query();
                    _toolbar.Enabled.Should().BeFalse("the toolbar queries the button while the dialog is open");
                    await action(Mock.Of<IProgressDialog>(), token);
                    if (whileOpen != null)
                    {
                        await whileOpen();
                    }
                }
                finally
                {
                    _isDialogOpen = false;
                }

                return new ProgressDialogResult(false);
            });
    }

    /// <summary>
    /// Models the toolbar button: it caches the enabled state of the command and refreshes it only when the command
    /// raises CanExecuteChanged or when the toolbar queries it explicitly (e.g. when the page is built).
    /// </summary>
    private sealed class FakeToolbarButton
    {
        private readonly ICommand _command;

        public FakeToolbarButton(ICommand command)
        {
            _command = command;
            _command.CanExecuteChanged += (_, _) => Query();
        }

        public bool Enabled { get; private set; }

        public void Query() => Enabled = _command.CanExecute(null);
    }

    [Fact]
    public async Task OnAppearing_SettingsButtonIsEnabledAgainAfterTheLoadingDialog()
    {
        SetupProgressDialog();

        _viewModel.OnAppearing();
        await Task.Delay(100);

        _toolbar.Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task OnAppearing_SettingsButtonIsEnabledAgainWhenThePageIsLeftDuringLoading()
    {
        // leaving the page cancels the dialog and the flow ends with an OperationCanceledException
        SetupProgressDialog(() => throw new OperationCanceledException());

        _viewModel.OnAppearing();
        await Task.Delay(100);

        _toolbar.Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task OnAppearing_SettingsButtonIsEnabledAgainAfterThePermissionMessageBox()
    {
        _bluetoothPermissionMock.Setup(p => p.CheckStatusAsync()).ReturnsAsync(PermissionStatus.Denied);
        _bluetoothPermissionMock.Setup(p => p.RequestAsync()).ReturnsAsync(PermissionStatus.Denied);
        SetupProgressDialog();
        _dialogServiceMock
            .Setup(d => d.ShowMessageBoxAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                _isDialogOpen = true;
                _toolbar.Query();
                _toolbar.Enabled.Should().BeFalse();
                await Task.Yield();
                _isDialogOpen = false;
            });

        _viewModel.OnAppearing();
        await Task.Delay(100);

        _toolbar.Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task AddCreation_SettingsButtonIsEnabledAgainAfterTheInputDialogIsCancelled()
    {
        SetupProgressDialog();
        _viewModel.OnAppearing();
        await Task.Delay(100);
        _dialogServiceMock
            .Setup(d => d.ShowInputDialogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<KeyboardType>(), It.IsAny<Predicate<string>>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                _isDialogOpen = true;
                _toolbar.Query();
                _toolbar.Enabled.Should().BeFalse();
                await Task.Yield();
                _isDialogOpen = false;
                return new InputDialogResult(false, string.Empty);
            });

        _viewModel.AddCreationCommand.Execute(null);
        await Task.Delay(100);

        _toolbar.Enabled.Should().BeTrue();

    }
}
