using BrickController2.BusinessLogic;
using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;
using BrickController2.DeviceManagement.Lego;
using BrickController2.DeviceManagement.Macros;
using BrickController2.DeviceManagement.Vengit;
using BrickController2.UI.Commands;
using BrickController2.UI.Services.Dialog;
using BrickController2.UI.Services.Navigation;
using BrickController2.UI.Services.Preferences;
using BrickController2.UI.Services.Translation;
using Microsoft.Maui.Graphics;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

using static BrickController2.DeviceManagement.Vengit.SBrickProtocol;

namespace BrickController2.UI.ViewModels
{
    public class ControllerActionPageViewModel : PageViewModelBase
    {
        private readonly ICreationManager _creationManager;
        private readonly IDeviceManager _deviceManager;
        private readonly IDialogService _dialogService;
        private readonly IPlayLogic _playLogic;
        private readonly IPreferencesService _preferences;

        private Device? _selectedDevice;
        private bool _initialized;

        public ControllerActionPageViewModel(
            INavigationService navigationService,
            ITranslationService translationService,
            ICreationManager creationManager,
            IDeviceManager deviceManager,
            IDialogService dialogService,
            IPlayLogic playLogic,
            IPreferencesService preferences,
            NavigationParameters parameters)
            : base(navigationService, translationService)
        {
            _creationManager = creationManager;
            _deviceManager = deviceManager;
            _dialogService = dialogService;
            _playLogic = playLogic;
            _preferences = preferences;

            ControllerAction = parameters.Get<ControllerAction?>("controlleraction", null);
            ControllerEvent = parameters.Get<ControllerEvent?>("controllerevent", null) ?? ControllerAction?.ControllerEvent!;

            var device = _deviceManager.GetDeviceById(ControllerAction?.DeviceId);
            if (ControllerAction is not null && device is not null)
            {
                Action.Channel = ControllerAction.Channel;
                Action.IsInvert = ControllerAction.IsInvert;
                Action.ChannelOutputType = ControllerAction.ChannelOutputType;
                Action.MaxServoAngle = ControllerAction.MaxServoAngle;
                Action.ButtonType = ControllerAction.ButtonType;
                Action.AxisType = ControllerAction.AxisType;
                Action.AxisCharacteristic = ControllerAction.AxisCharacteristic;
                Action.MaxOutputPercent = ControllerAction.MaxOutputPercent;
                Action.AxisActiveZonePercent = ControllerAction.AxisActiveZonePercent;
                Action.AxisDeadZonePercent = ControllerAction.AxisDeadZonePercent;
                Action.ServoBaseAngle = ControllerAction.ServoBaseAngle;
                Action.StepperAngle = ControllerAction.StepperAngle;
                Action.SequenceName = ControllerAction.SequenceName;
                Action.MacroId = ControllerAction.MacroId;
                Action.MacroChoice = ControllerAction.MacroChoice;
            }
            else
            {
                var lastSelectedDeviceId = _preferences.Get<string>("LastSelectedDeviceId", string.Empty, "com.scn.BrickController2.ControllerActionPage");
                device = _deviceManager.GetDeviceById(lastSelectedDeviceId) ?? _deviceManager.Devices.FirstOrDefault(d => d.HasOutputChannel);
                Action.Channel = 0;
                Action.IsInvert = false;
                Action.ChannelOutputType = ChannelOutputType.NormalMotor;
                Action.MaxServoAngle = 90;
                Action.ButtonType = ControllerButtonType.Normal;
                Action.AxisType = ControllerAxisType.Normal;
                Action.AxisCharacteristic = ControllerAxisCharacteristic.Linear;
                Action.MaxOutputPercent = 100;
                Action.AxisActiveZonePercent = 100;
                Action.AxisDeadZonePercent = 0;
                Action.ServoBaseAngle = 0;
                Action.StepperAngle = 90;
                Action.SequenceName = string.Empty;
                Action.MacroId = string.Empty;
                Action.MacroChoice = default;
            }

            // do validation of current channel settings
            SelectedDevice = device;

            Action.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(Action.Channel))
                {
                    if (Action.HasChannel)
                    {
                        // validate output type for given channel change
                        ValidateChannelType(Action.Channel, Action.ChannelOutputType);
                        NotifySBrickLightChanges();
                        ClearUnsupportedMacro();
                    }
                    NotifyScopeChanges();
                }
            };

            SaveControllerActionCommand = new SafeCommand(async () => await SaveControllerActionAsync(), () => SelectedDevice != null && !_dialogService.IsDialogOpen);
            SelectDeviceCommand = new SafeCommand(async () => await SelectDeviceAsync());
            SelectScopeCommand = new SafeCommand(async () => await SelectScopeAsync(), () => SupportsDeviceScope);
            OpenDeviceDetailsCommand = new SafeCommand(async () => await OpenDeviceDetailsAsync(), () => SelectedDevice != null);
            SelectChannelOutputTypeCommand = new SafeCommand(async () => await SelectChannelOutputTypeAsync(), () => SelectedDevice != null);
            OpenChannelSetupCommand = new SafeCommand(async () => await OpenChannelSetupAsync(), () => SelectedDevice != null);
            SelectButtonTypeCommand = new SafeCommand(async () => await SelectButtonTypeAsync());
            SelectSequenceCommand = new SafeCommand(async () => await SelectSequenceAsync());
            OpenSequenceEditorCommand = new SafeCommand(async () => await OpenSequenceEditorAsync());
            SelectMacroCommand = new SafeCommand(async () => await SelectMacroAsync(), () => HasMacros);
            SelectMacroChoiceCommand = new SafeCommand(async () => await SelectMacroChoiceAsync(), () => SelectedMacro != null && SelectedMacro.Choices.Count > 0);
            ReloadMacrosCommand = new SafeCommand(async () => await ReloadMacrosAsync(SelectedDevice!, DisappearingToken), () => SelectedDevice != null);
            SelectAxisTypeCommand = new SafeCommand(async () => await SelectAxisTypeAsync());
            SelectAxisCharacteristicCommand = new SafeCommand(async () => await SelectAxisCharacteristicAsync());
            OpenDeviceSettingsPageCommand = new SafeCommand(async () => await OpenDeviceSettingsAsync(SelectedDevice!), () => SelectedDevice != null);
        }

        public ObservableCollection<Device> Devices => _deviceManager.Devices;
        public ObservableCollection<string> Sequences => new ObservableCollection<string>(_creationManager.Sequences.Select(s => s.Name).ToArray());

        public System.Collections.Generic.IReadOnlyList<MacroDescriptor> AvailableMacros
            => _selectedDevice?.AvailableMacros ?? [];

        public bool HasMacros => _selectedDevice?.SupportsMacros == true;

        public bool SupportsChannelMacros => SupportsMacroScope(MacroScope.Channel);

        public bool SupportsDeviceScope => SupportsMacroScope(MacroScope.Device);

        public bool IsChannelScope => Action.HasChannel;
        public string ScopeDisplayName => Translate(IsChannelScope ? "Channel" : "Device");

        public MacroDescriptor? SelectedMacro
            => AvailableMacros.FirstOrDefault(m => m.Id == Action.MacroId && m.Scope == Action.MacroScope);

        public string SelectedMacroDisplayName
            => SelectedMacro is null ? string.Empty : Translate(SelectedMacro.NameKey);

        public bool HasMacroChoices => SelectedMacro?.Choices.Count > 0;

        public string SelectedMacroChoiceDisplayName
        {
            get
            {
                var macro = SelectedMacro;
                if (macro is null || !Action.MacroChoice.HasValue)
                {
                    return string.Empty;
                }
                var choice = macro.Choices.FirstOrDefault(c => c.Value.ValueEquals(Action.MacroChoice));
                return choice is null ? string.Empty : Translate(choice.LabelKey);
            }
        }

        public ControllerEvent? ControllerEvent { get; }
        public ControllerAction? ControllerAction { get; }

        public Device? SelectedDevice
        {
            get { return _selectedDevice; }
            set
            {
                // precheck
                if (_selectedDevice?.Id is not null && _selectedDevice.Id != value!.Id)
                {
                    Action.MacroId = string.Empty;
                    Action.MacroChoice = default;
                }

                _selectedDevice = value;
                Action.DeviceId = value!.Id;

                if (!Action.HasChannel && !SupportsDeviceScope)
                {
                    // device scope is not available for the new device
                    Action.MacroId = string.Empty;
                    Action.MacroChoice = default;
                    Action.Channel = 0;
                }

                ValidateCurrentButtonType();
                ValidateCurrentChannelSettings();

                RaisePropertyChanged();
                RaisePropertyChanged(nameof(AvailableMacros));
                RaisePropertyChanged(nameof(HasMacros));
                NotifyScopeChanges();
                RaisePropertyChanged(nameof(SelectedMacro));
                RaisePropertyChanged(nameof(SelectedMacroDisplayName));
                RaisePropertyChanged(nameof(SelectedMacroChoiceDisplayName));
                RaisePropertyChanged(nameof(HasMacroChoices));
                SelectMacroCommand.RaiseCanExecuteChanged();
                SelectMacroChoiceCommand.RaiseCanExecuteChanged();
                NotifySBrickLightChanges();
            }
        }

        public ControllerAction Action { get; } = new ControllerAction();

        public bool SBrickUseRgbPortMode
        {
            // 0 micro channel means no micro channel but RGB port
            get { return SelectedDevice is SBrickLightDevice && SBrickLightSubchannel == 0; }
            set
            {
                if (SBrickUseRgbPortMode != value)
                {
                    // apply switch change
                    Action.Channel = value ?
                        // reset any subchannel
                        SBrickLightPort :
                        // switch to the first micro channel
                        SBrickLightPort + LIGHT_PORTS_COUNT * 1;

                    RaisePropertyChanged();
                    NotifySBrickLightChanges();
                }
            }
        }
        public Color SBrickChannelColor
        {
            get
            {
                if (SelectedDevice is SBrickLightDevice light)
                {
                    var color = light.GetDefaultChannelColor(Action.Channel);
                    return Color.FromRgb(color.R, color.G, color.B);
                }
                return Colors.Black;
            }
        }

        public ICommand SaveControllerActionCommand { get; }
        public ICommand SelectDeviceCommand { get; }
        public ICommand SelectScopeCommand { get; }
        public ICommand SelectChannelOutputTypeCommand { get; }
        public ICommand OpenDeviceDetailsCommand { get; }
        public ICommand OpenChannelSetupCommand { get; }
        public ICommand SelectButtonTypeCommand { get; }
        public ICommand SelectSequenceCommand { get; }
        public ICommand OpenSequenceEditorCommand { get; }
        public ICommand SelectMacroCommand { get; }
        public ICommand SelectMacroChoiceCommand { get; }
        public ICommand ReloadMacrosCommand { get; }
        public ICommand SelectAxisTypeCommand { get; }
        public ICommand SelectAxisCharacteristicCommand { get; }
        public ICommand OpenDeviceSettingsPageCommand { get; }

        public override void OnAppearing()
        {
            base.OnAppearing();
            if (_initialized)
            {
                // revalidate channel settings - e.g. Technic Move might have changed its settings on a child page
                RaisePropertyChanged(nameof(SelectedDevice));
                ValidateCurrentChannelSettings();
                NotifySBrickLightChanges();
            }
            _initialized = true;
        }
        public override void OnDisappearing()
        {
            _preferences.Set<string>("LastSelectedDeviceId", _selectedDevice!.Id, "com.scn.BrickController2.ControllerActionPage");

            base.OnDisappearing();
        }

        private int SBrickLightPort => !Action.HasChannel ? 0 : Action.Channel % LIGHT_PORTS_COUNT;
        private int SBrickLightSubchannel => !Action.HasChannel ? 0 : Action.Channel / LIGHT_PORTS_COUNT;

        private bool SupportsMacroScope(MacroScope scope) =>
            ControllerEvent?.EventType == PlatformServices.InputDevice.InputDeviceEventType.Button &&
            DeviceSupportsMacroScope(scope);

        private bool DeviceSupportsMacroScope(MacroScope scope) =>
            _selectedDevice?.SupportsMacros == true &&
            (_selectedDevice?.SupportsDynamicMacros == true || AvailableMacros.Any(m => m.Scope == scope));

        private async Task SaveControllerActionAsync()
        {
            if (SelectedDevice == null)
            {
                await _dialogService.ShowMessageBoxAsync(
                    Translate("Warning"),
                    Translate("SelectDeviceBeforeSaving"),
                    Translate("Ok"),
                    DisappearingToken);
                return;
            }

            // do validation of the current action
            if (!_playLogic.ValidateControllerAction(Action))
            {
                await _dialogService.ShowMessageBoxAsync(
                    Translate("Warning"),
                    Translate("ActionNotValid"),
                    Translate("Ok"),
                    DisappearingToken);
                return;
            }

            await _dialogService.ShowProgressDialogAsync(
                false,
                async (progressDialog, token) =>
                {
                    if (ControllerAction != null)
                    {
                        await _creationManager.UpdateControllerActionAsync(
                            ControllerAction,
                            Action.DeviceId,
                            Action.Channel,
                            Action.IsInvert,
                            Action.ButtonType,
                            Action.AxisType,
                            Action.AxisCharacteristic,
                            Action.MaxOutputPercent,
                            Action.AxisActiveZonePercent,
                            Action.AxisDeadZonePercent,
                            Action.ChannelOutputType,
                            Action.MaxServoAngle,
                            Action.ServoBaseAngle,
                            Action.StepperAngle,
                            Action.SequenceName,
                            Action.MacroId,
                            Action.MacroChoice);
                    }
                    else
                    {
                        await _creationManager.AddOrUpdateControllerActionAsync(
                            ControllerEvent!,
                            Action.DeviceId,
                            Action.Channel,
                            Action.IsInvert,
                            Action.ButtonType,
                            Action.AxisType,
                            Action.AxisCharacteristic,
                            Action.MaxOutputPercent,
                            Action.AxisActiveZonePercent,
                            Action.AxisDeadZonePercent,
                            Action.ChannelOutputType,
                            Action.MaxServoAngle,
                            Action.ServoBaseAngle,
                            Action.StepperAngle,
                            Action.SequenceName,
                            Action.MacroId,
                            Action.MacroChoice);
                    }
                },
                Translate("Saving"),
                token: DisappearingToken);

            await NavigationService.NavigateBackAsync();
        }

        private async Task SelectDeviceAsync()
        {
            var result = await _dialogService.ShowSelectionDialogAsync(
                // apply device filter for output channels only
                Devices.Where(d => d.HasOutputChannel),
                Translate("SelectDevice"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                SelectedDevice = result.SelectedItem;
            }
        }

        private void ClearUnsupportedMacro()
        {
            if (string.IsNullOrEmpty(Action.MacroId) || SelectedDevice is null)
            {
                return;
            }

            var macro = SelectedDevice.AvailableMacros.FirstOrDefault(m => m.Id == Action.MacroId && m.Scope == MacroScope.Channel);
            if (macro is null || macro.SupportsChannel(Action.Channel))
            {
                return;
            }

            Action.MacroId = string.Empty;
            Action.MacroChoice = default;

            RaisePropertyChanged(nameof(HasMacroChoices));
            RaisePropertyChanged(nameof(SelectedMacro));
            RaisePropertyChanged(nameof(SelectedMacroDisplayName));
            RaisePropertyChanged(nameof(SelectedMacroChoiceDisplayName));
            SelectMacroChoiceCommand.RaiseCanExecuteChanged();
        }

        private async Task SelectScopeAsync()
        {
            var channelName = Translate("Channel");
            var deviceName = Translate("Device");

            var result = await _dialogService.ShowSelectionDialogAsync(
                [channelName, deviceName],
                Translate("Scope"),
                Translate("Cancel"),
                DisappearingToken);

            var toChannel = result.SelectedItem == channelName;
            if (!result.IsOk || toChannel == IsChannelScope)
            {
                return;
            }

            // macro selection is scope specific
            Action.MacroId = string.Empty;
            Action.MacroChoice = default;

            if (toChannel)
            {
                Action.Channel = 0;
                ValidateCurrentButtonType();
                ValidateCurrentChannelSettings();
            }
            else
            {
                Action.ButtonType = ControllerButtonType.Macro;
                Action.Channel = ControllerAction.NoChannel;
            }

            RaisePropertyChanged(nameof(SelectedMacro));
            RaisePropertyChanged(nameof(SelectedMacroDisplayName));
            RaisePropertyChanged(nameof(SelectedMacroChoiceDisplayName));
            RaisePropertyChanged(nameof(HasMacroChoices));
            SelectMacroChoiceCommand.RaiseCanExecuteChanged();
            NotifyScopeChanges();
        }

        private void NotifyScopeChanges()
        {
            RaisePropertyChanged(nameof(SupportsDeviceScope));
            RaisePropertyChanged(nameof(IsChannelScope));
            RaisePropertyChanged(nameof(ScopeDisplayName));
            SelectScopeCommand?.RaiseCanExecuteChanged();
        }

        private async Task OpenDeviceDetailsAsync()
        {
            if (SelectedDevice == null)
            {
                return;
            }

            await NavigationService.NavigateToAsync<DevicePageViewModel>(new NavigationParameters(("device", SelectedDevice)));
        }

        private async Task SelectChannelOutputTypeAsync()
        {
            // do filtering based on device capabilities
            var channelOutputTypes = Enum.GetValues<ChannelOutputType>()
                .Where(x => SelectedDevice?.IsOutputTypeSupported(Action.Channel, x) ?? true)
                .Select(x => Enum.GetName(x)!)
                .ToArray();

            var result = await _dialogService.ShowSelectionDialogAsync(
                channelOutputTypes,
                Translate("ChannelType"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                Action.ChannelOutputType = Enum.Parse<ChannelOutputType>(result.SelectedItem);
            }
        }

        private async Task OpenChannelSetupAsync()
        {
            if (SelectedDevice == null)
            {
                return;
            }

            await NavigationService.NavigateToAsync<ChannelSetupPageViewModel>(new NavigationParameters(("device", SelectedDevice), ("controlleraction", Action)));
        }

        private Task OpenDeviceSettingsAsync(Device device) => NavigationService.NavigateToAsync<DeviceSettingsPageViewModel>(new(device));

        private async Task SelectButtonTypeAsync()
        {
            var allowMacro = SupportsMacroScope(Action.MacroScope);
            var channelScope = IsChannelScope;
            var buttonTypes = Enum.GetNames<ControllerButtonType>()
                .Where(n => (channelScope && n != nameof(ControllerButtonType.Macro)) ||
                        (allowMacro && n == nameof(ControllerButtonType.Macro)))
                .ToArray();

            var result = await _dialogService.ShowSelectionDialogAsync(
                buttonTypes,
                Translate("ButtonType"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                Action.ButtonType = Enum.Parse<ControllerButtonType>(result.SelectedItem);
                ValidateCurrentChannelSettings();
            }
        }

        private async Task SelectSequenceAsync()
        {
            if (Sequences.Any())
            {
                var result = await _dialogService.ShowSelectionDialogAsync(
                    Sequences,
                    Translate("SelectSequence"),
                    Translate("Cancel"),
                    DisappearingToken);

                if (result.IsOk)
                {
                    Action.SequenceName = result.SelectedItem;
                }
            }
            else
            {
                await _dialogService.ShowMessageBoxAsync(
                    Translate("Warning"),
                    Translate("NoSequences"),
                    Translate("Ok"),
                    DisappearingToken);
            }
        }

        private async Task OpenSequenceEditorAsync()
        {
            var selectedSequence = _creationManager.Sequences.FirstOrDefault(s => s.Name == Action.SequenceName);

            if (selectedSequence != null)
            {
                await NavigationService.NavigateToAsync<SequenceEditorPageViewModel>(new NavigationParameters(("sequence", selectedSequence)));
            }
            else
            {
                await _dialogService.ShowMessageBoxAsync(
                    Translate("Warning"),
                    Translate("MissingSequence"),
                    Translate("Ok"),
                    DisappearingToken);
            }
        }

        private async Task SelectMacroAsync()
        {
            var actionScope = Action.MacroScope;
            var macros = AvailableMacros
                .Where(m => m.Scope == actionScope && (!Action.HasChannel || m.SupportsChannel(Action.Channel)))
                .ToArray();
            if (SelectedDevice is null || macros.Length == 0)
            {
                await _dialogService.ShowMessageBoxAsync(
                    Translate("Warning"),
                    Translate("NoMacrosAvailable"),
                    Translate("Ok"),
                    DisappearingToken);
                return;
            }

            var labels = macros.Select(m => Translate(m.NameKey)).ToArray();
            var result = await _dialogService.ShowSelectionDialogAsync(
                labels,
                Translate("SelectMacro"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                var index = Array.IndexOf(labels, result.SelectedItem);
                if (index >= 0)
                {
                    var macro = macros[index];
                    if (Action.MacroId != macro.Id)
                    {
                        SetSelectedChoice(macro.Choices.Count > 0 ? macro.Choices[0] : null);
                    }
                    Action.MacroId = macro.Id;
                    RaisePropertyChanged(nameof(SelectedMacro));
                    RaisePropertyChanged(nameof(SelectedMacroDisplayName));
                    RaisePropertyChanged(nameof(SelectedMacroChoiceDisplayName));
                    RaisePropertyChanged(nameof(HasMacroChoices));
                    SelectMacroChoiceCommand.RaiseCanExecuteChanged();
                }
            }
        }

        private async Task SelectMacroChoiceAsync()
        {
            var macro = SelectedMacro;
            if (macro is null || macro.Choices.Count == 0)
            {
                return;
            }

            var labels = macro.Choices.Select(c => Translate(c.LabelKey)).ToArray();

            var result = await _dialogService.ShowSelectionDialogAsync(
                labels,
                Translate("SelectMacroChoice"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                var index = Array.IndexOf(labels, result.SelectedItem);
                if (index >= 0)
                {
                    SetSelectedChoice(macro.Choices[index]);
                    RaisePropertyChanged(nameof(SelectedMacroChoiceDisplayName));
                    RaisePropertyChanged(nameof(HasMacroChoices));
                }
            }
        }

        private async Task ReloadMacrosAsync(Device device, CancellationToken token)
        {
            var connectionResult = DeviceConnectionResult.Ok;

            var reloadFailed = false;
            var ownsConnection = false;
            var dialogResult = await _dialogService.ShowProgressDialogAsync(
                false,
                async (progressDialog, ct) =>
                {
                    if (device.DeviceState != DeviceState.Connected)
                    {
                        ownsConnection = true;
                        connectionResult = await device.ConnectAsync(
                            reconnect: false,
                            onDeviceDisconnected: default!,
                            [],
                            startOutputProcessing: false,
                            requestDeviceInformation: false,
                            ct);
                    }

                    if (device.DeviceState == DeviceState.Connected)
                    {
                        try
                        {
                            await device.GetMacrosAsync(forceRefresh: true, ct);
                        }
                        catch (MacroDiscoveryException)
                        {
                            reloadFailed = true;
                        }
                    }
                },
                Translate("ConnectingTo"),
                device.Name,
                Translate("Cancel"),
                token);

            var connected = device.DeviceState == DeviceState.Connected;

            try
            {
                if (ownsConnection)
                {
                    await device.DisconnectAsync();
                }
            }
            finally
            {
                if (reloadFailed)
                {
                    await _dialogService.ShowMessageBoxAsync(
                        Translate("Warning"),
                        Translate("FailedToReloadMacros"),
                        Translate("Ok"),
                        token);
                }
                else if (!dialogResult.IsCancelled && connectionResult == DeviceConnectionResult.Error)
                {
                    await _dialogService.ShowMessageBoxAsync(
                        Translate("Warning"),
                        Translate("FailedToConnect"),
                        Translate("Ok"),
                        token);
                }
                else if (connected && device == SelectedDevice)
                {
                    RaisePropertyChanged(nameof(AvailableMacros));
                    RaisePropertyChanged(nameof(HasMacros));
                    RaisePropertyChanged(nameof(SelectedMacro));
                    RaisePropertyChanged(nameof(SelectedMacroDisplayName));
                    RaisePropertyChanged(nameof(SelectedMacroChoiceDisplayName));
                    RaisePropertyChanged(nameof(HasMacroChoices));
                    SelectMacroCommand.RaiseCanExecuteChanged();
                    SelectMacroChoiceCommand.RaiseCanExecuteChanged();
                }
            }
        }

        private void SetSelectedChoice(MacroChoice? choice)
        {
            Action.MacroChoice = choice?.Value ?? default;
        }

        private async Task SelectAxisTypeAsync()
        {
            var allowAxisMacro = IsChannelScope && DeviceSupportsMacroScope(MacroScope.Channel);
            var result = await _dialogService.ShowSelectionDialogAsync(
                Enum.GetNames(typeof(ControllerAxisType))
                    .Where(n => allowAxisMacro || n != nameof(ControllerAxisType.Macro))
                    .ToArray(),
                Translate("AxisType"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                Action.AxisType = (ControllerAxisType)Enum.Parse(typeof(ControllerAxisType), result.SelectedItem);
            }
        }

        private async Task SelectAxisCharacteristicAsync()
        {
            var result = await _dialogService.ShowSelectionDialogAsync(
                Enum.GetNames(typeof(ControllerAxisCharacteristic)),
                Translate("AxisCharacteristic"),
                Translate("Cancel"),
                DisappearingToken);

            if (result.IsOk)
            {
                Action.AxisCharacteristic = (ControllerAxisCharacteristic)Enum.Parse(typeof(ControllerAxisCharacteristic), result.SelectedItem);
            }
        }

        private void ValidateCurrentButtonType()
        {
            if (Action.ButtonType == ControllerButtonType.Macro &&
                !SupportsMacroScope(Action.MacroScope))
            {
                Action.ButtonType = ControllerButtonType.Normal;
                Action.MacroId = string.Empty;
                Action.MacroChoice = default;
            }
        }

        private void ValidateCurrentChannelSettings()
        {
            if (!Action.HasChannel && Action.ButtonType == ControllerButtonType.Macro)
            {
                // device scope has no channel settings
                return;
            }

            if (_selectedDevice!.NumberOfChannels <= Action.Channel)
            {
                if (_selectedDevice is TechnicMoveDevice technicDevice && technicDevice.EnablePlayVmMode)
                {
                    ValidateChannelType(TechnicMoveDevice.CHANNEL_VM, Action.ChannelOutputType);
                }
                else if (_selectedDevice is SBrickLightDevice)
                {
                    if (SBrickLightSubchannel > LIGHT_SUBCHANNEL_COUNT)
                    {
                        ValidateChannelType(SBrickLightPort, Action.ChannelOutputType);
                    }
                }
                // find first suitable channel to assign
                else if (!TryApplySuitableChannelChannel(Action.ChannelOutputType))
                {
                    ValidateChannelType(0, Action.ChannelOutputType);
                }
            }
            else if (!Action.HasChannel && Action.ButtonType != ControllerButtonType.Macro)
            {
                // reset channel
                Action.Channel = 0;
            }
            else
            {
                // check if device supports the selected channel output type for given channel
                if (_selectedDevice is TechnicMoveDevice technicDevice &&
                    technicDevice.EnablePlayVmMode &&
                    Action.Channel <= 1)
                {
                    // channels A and B are not supported for PLAYVM mode
                    UpdateChannelAndType(TechnicMoveDevice.CHANNEL_VM, ChannelOutputType.NormalMotor);
                }
                else
                {
                    ValidateChannelType(Action.Channel, Action.ChannelOutputType);
                }
            }
        }

        private bool TryApplySuitableChannelChannel(ChannelOutputType outputType)
        {
            for (int channel = 0; channel < _selectedDevice!.NumberOfChannels; channel++)
            {
                if (_selectedDevice.IsOutputTypeSupported(channel, outputType))
                {
                    UpdateChannelAndType(channel, outputType);
                    return true;
                }
            }

            return false;
        }

        private void ValidateChannelType(int channel, ChannelOutputType outputType)
        {
            if (!_selectedDevice!.IsOutputTypeSupported(channel, outputType))
            {
                // select first supported output type for the channel
                outputType = Enum.GetValues<ChannelOutputType>()
                    .First(t => _selectedDevice.IsOutputTypeSupported(channel, t));
            }
            UpdateChannelAndType(channel, outputType);
        }

        private void UpdateChannelAndType(int channel, ChannelOutputType outputType)
        {
            // do not trigger unnecessary changes
            if (Action.Channel != channel)
            {
                Action.Channel = channel;
            }
            if (Action.ChannelOutputType != outputType)
            {
                Action.ChannelOutputType = outputType;
            }
        }

        private void NotifySBrickLightChanges()
        {
            // enforce change - e.g. if device has changed settings or selected device has been changed
            if (SBrickUseRgbPortMode)
            {
                RaisePropertyChanged(nameof(SBrickChannelColor));
            }
        }
    }
}
