using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class PowerBoxMBatteryChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.PowerBoxMBattery;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public PowerBoxMBatteryChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(PowerBoxMBatteryChannel0);
    }
}
