using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class MK5ChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.MK5;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public MK5ChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(MK5Channel0, MK5Channel1, MK5Channel2, MK5Channel3, MK5Channel4);
    }
}
