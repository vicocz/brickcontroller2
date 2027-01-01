using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class MK4ChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.MK4;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public MK4ChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(MK4Channel0, MK4Channel1, MK4Channel2, MK4Channel3);
    }
}
