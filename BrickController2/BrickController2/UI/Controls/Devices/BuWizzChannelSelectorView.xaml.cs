using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class BuWizzChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.BuWizz;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public BuWizzChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(BuWizzChannel0, BuWizzChannel1, BuWizzChannel2, BuWizzChannel3);
    }
}
