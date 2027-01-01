using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class PfxBrickChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.PfxBrick;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public PfxBrickChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(PfxBrickChannelA, PfxBrickChannelB, PfxBrickChannel1, PfxBrickChannel2, PfxBrickChannel3, PfxBrickChannel4, PfxBrickChannel5, PfxBrickChannel6, PfxBrickChannel7, PfxBrickChannel8);
    }
}
