using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class BoostChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.Boost;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public BoostChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(BoostChannelA, BoostChannelB, BoostChannelC, BoostChannelD);
    }
}
