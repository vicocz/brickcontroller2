# LEGO Technic Move Hub

LEGO Technic Move Hub is a Bluetooth LE hub with three motor ports (A, B, C) and six light outputs.

![Technic Move](../../../../BrickController2/BrickController2/UI/Images/technicmove_image.png)

The hub operates in one of two modes:

- **PLAYVM mode** is compatible with the original LEGO app. Port C works as a steering servo and the virtual channel **AB** drives ports A and B together as drive motors.
- **Regular mode** offers richer support of output types. Ports A, B and C work as independent channels (motor, stepper and, on port C, also servo).

The mode is selected in the device [settings](#settings).

## Channels

The device exposes 9 channels:

| Channels | Purpose | Output | Output type (PLAYVM mode) | Output type (regular mode) |
|---|---|---|---|---|
| 1 - 2 | Ports A, B | -100 % to +100 % | Motor | Motor, stepper |
| 3 | Port C | -100 % to +100 % | Servo (steering) | Motor, servo, stepper |
| 4 - 9 | Lights 1 - 6 | 0 % to 100 % | Light | Light |

## Stepper mode

Available in regular mode only. Each press of a controller button or full axis value (+100 % or -100 %) rotates the motor by the configured **Stepper angle** (set in the channel setup). A positive value turns the motor forward, a negative value turns it backward. Holding the input at full value does not repeat the step. Return the input to neutral, then press or push it again for the next step.

## Getting started

1. Power on the hub.
2. Open the device list and press ![](../../../icons/search.svg) **Scan for new devices**. Found devices are added to the list.
3. Use the device in a creation: assign its channels to controller actions.

## Settings

- **PLAYVM mode**: Enables PLAYVM mode. When disabled, regular mode is used. The default is enabled.

## See also

- [Channel setup](../../pages/channel-setup/README.md) (for port C in PLAYVM mode)
- [Devices](../../pages/device-list/README.md)
- [Controller action](../../pages/controller-action/README.md)
