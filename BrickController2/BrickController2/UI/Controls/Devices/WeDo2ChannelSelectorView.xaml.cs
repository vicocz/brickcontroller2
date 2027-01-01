using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class WeDo2ChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.WeDo2;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public WeDo2ChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(WedoChannel0, WedoChannel1);
    }
}
