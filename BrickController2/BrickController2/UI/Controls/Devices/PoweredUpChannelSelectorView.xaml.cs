using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class PoweredUpChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.PoweredUp;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public PoweredUpChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(PoweredUpChannel0, PoweredUpChannel1);
    }
}
