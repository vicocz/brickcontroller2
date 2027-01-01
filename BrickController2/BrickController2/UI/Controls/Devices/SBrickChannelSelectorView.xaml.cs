using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class SBrickChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.SBrick;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public SBrickChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(SBrickChannel0, SBrickChannel1, SBrickChannel2, SBrickChannel3);
    }
}
