using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class DuploTrainHubChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.DuploTrainHub;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public DuploTrainHubChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(DuploTrainHubChannel0);
    }
}
