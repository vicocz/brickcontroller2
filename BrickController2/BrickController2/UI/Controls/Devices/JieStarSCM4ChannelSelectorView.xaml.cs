using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class JieStarSCM4ChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.JieStarSCM4;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public JieStarSCM4ChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(JieStarSCM4Channel0, JieStarSCM4Channel1, JieStarSCM4Channel2, JieStarSCM4Channel3);
    }
}
