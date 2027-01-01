using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class TechnicHubChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.TechnicHub;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public TechnicHubChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(TechnicHubChannel0, TechnicHubChannel1, TechnicHubChannel2, TechnicHubChannel3);
    }
}
