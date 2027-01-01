using BrickController2.DeviceManagement;

namespace BrickController2.UI.Controls.Devices;

public partial class CircuitCubesChannelSelectorView : DeviceChannelSelectorViewBase, IDeviceChannelSelectorView
{
    public static DeviceType DeviceType => DeviceType.CircuitCubes;
    protected override DeviceType SelectorDeviceType => DeviceType;

    public CircuitCubesChannelSelectorView()
    {
        InitializeComponent();
        RegisterChannelButtons(CircuitCubesA, CircuitCubesB, CircuitCubesC);
    }
}
