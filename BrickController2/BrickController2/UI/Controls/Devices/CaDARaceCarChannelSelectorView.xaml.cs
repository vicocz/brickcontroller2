using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class CaDARaceCarChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.CaDA_RaceCar;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public CaDARaceCarChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(CaDARaceCarChannel0, CaDARaceCarChannel1, CaDARaceCarChannel2, CaDARaceCarChannel3);
    }
}
