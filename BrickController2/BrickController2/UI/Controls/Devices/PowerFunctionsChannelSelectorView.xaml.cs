using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class PowerFunctionsChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.Infrared;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public PowerFunctionsChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(PowerFunctionsChannel0, PowerFunctionsChannel1);
    }
}
