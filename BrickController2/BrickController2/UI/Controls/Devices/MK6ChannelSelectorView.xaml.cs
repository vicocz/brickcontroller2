using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class MK6ChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.MK6;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public MK6ChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(MK6Channel0, MK6Channel1, MK6Channel2, MK6Channel3, MK6Channel4, MK6Channel5);
    }
}
