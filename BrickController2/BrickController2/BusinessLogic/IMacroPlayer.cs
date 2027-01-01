using System.Threading.Tasks;
using BrickController2.CreationManagement;
using BrickController2.DeviceManagement;

namespace BrickController2.BusinessLogic;

public interface IMacroPlayer
{
    void Start();

    /// <summary>Switches all active toggles off and waits for pending calls.</summary>
    Task StopAsync();

    /// <summary>Runs a one-shot/repeatable macro, or flips the state of a toggle macro.</summary>
    void Invoke(Device device, ControllerAction action);

    /// <summary>Sets explicit state of a toggle macro (no-op if unchanged); other macros run when <paramref name="active"/> is true.</summary>
    void SetActive(Device device, ControllerAction action, bool active);
}
