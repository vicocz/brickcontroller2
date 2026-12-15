using System;
using System.Buffers.Binary;

namespace BrickController2.Protocols;

/// <summary>Run state of the PLAYVM bytecode VM on port 0x36.</summary>
internal enum PlayVmState
{
    Unknown,
    Running,
    Stopping,
    Stopped,
    Executing,
}

/// <summary>
/// Contains implementation of Lego Wireless Protocol
/// Inspired by <see href="https://github.com/toorisrael/LEGO-Porsche-Controller/blob/main/utils/lwp3_definitions.py"/>
/// </summary>
internal static class LegoWirelessProtocol
{
    /// <summary>
    /// LEGO wireless protocol v3 service UUID
    /// </summary>
    public static readonly Guid ServiceUuid = new("00001623-1212-efde-1623-785feabcd123");
    /// <summary>
    /// LEGO wireless protocol v3 characteristic UUID
    /// </summary>
    public static readonly Guid CharacteristicUuid = new("00001624-1212-efde-1623-785feabcd123");

    // message types
    public const byte MESSAGE_TYPE_HUB_PROPERTIES = 0x01;
    public const byte MESSAGE_TYPE_HUB_ACTIONS = 0x02;
    public const byte MESSAGE_TYPE_HUB_ATTACHED_IO = 0x04;
    public const byte MESSAGE_TYPE_HW_NETWORK_COMMANDS = 0x08;
    public const byte MESSAGE_TYPE_PORT_INFORMATION_REQUEST = 0x21;
    public const byte MESSAGE_TYPE_PORT_VALUE = 0x45;
    public const byte MESSAGE_TYPE_PORT_VALUE_COMBINED = 0x46;
    public const byte MESSAGE_TYPE_OUTPUT_COMMAND_FEEDBACK = 0x82;

    // TechnicMove hub ports
    public const byte PORT_DRIVE_MOTOR_1 = 0x32;
    public const byte PORT_DRIVE_MOTOR_2 = 0x33;
    public const byte PORT_STEERING_MOTOR = 0x34;
    public const byte PORT_6LEDS = 0x35;
    public const byte PORT_HUB_LED = 0x3F;

    // port modes
    public const byte PORT_MODE_0 = 0x00;
    public const byte PORT_MODE_1 = 0x01;
    public const byte PORT_MODE_2 = 0x02;
    public const byte PORT_MODE_3 = 0x03;
    public const byte PORT_MODE_4 = 0x04;

    // output command
    public const byte PORT_OUTPUT_COMMAND = 0x81;

    public const byte PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT = 0x51;

    public const byte PORT_VALUE_OUTPUT_BRAKE = 0x00;

    // - output / playvm command
    public const byte PORT_PLAYVM = 0x36;

    public const byte PLAYVM_LIGHTS_OFF_OFF = 0x04;
    public const byte PLAYVM_CALIBRATE_STEERING = 0x08;
    public const byte PLAYVM_COMMAND = 0x10;

    /// <summary>I/O type reported by the hub when the PLAYVM port is attached.</summary>
    public const ushort PLAYVM_IO_TYPE = 0x0059;

    // - PLAYVM lifecycle frames (port 0x36 input opcodes: 0 = stop, 1 = start, 4 = arm)
    public static readonly byte[] PlayVmStop = [0x0A, 0x00, PORT_OUTPUT_COMMAND, PORT_PLAYVM, FEEDBACK_ACTION_BOTH, PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, 0x00, 0x00, 0x00, 0x00];
    public static readonly byte[] PlayVmStart = [0x08, 0x00, PORT_OUTPUT_COMMAND, PORT_PLAYVM, FEEDBACK_ACTION_BOTH, PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, 0x00, 0x01];
    public static readonly byte[] PlayVmArm = [0x09, 0x00, PORT_OUTPUT_COMMAND, PORT_PLAYVM, FEEDBACK_ACTION_BOTH, PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, 0x00, 0x04, 0x01];
    // Port Information Request (port value) - asks for the current VM state
    public static readonly byte[] PlayVmStateRequest = [0x05, 0x00, MESSAGE_TYPE_PORT_INFORMATION_REQUEST, PORT_PLAYVM, 0x00];
    // Hub Action: Disconnect
    public static readonly byte[] HubActionDisconnect = [0x04, 0x00, MESSAGE_TYPE_HUB_ACTIONS, 0x02];

    public static byte[] BuildPlayVmStateSubscribe() => BuildPortInputFormatSetup(PORT_PLAYVM, PORT_MODE_0, interval: 1);

    /// <summary>
    /// Decodes a Port Value notification of the PLAYVM port (<c>0c 00 45 36 a b ...</c>).
    /// Returns false for any other message.
    /// </summary>
    public static bool TryParsePlayVmState(ReadOnlySpan<byte> data, out PlayVmState state)
    {
        state = PlayVmState.Unknown;
        if (data.Length < 6 || data[2] != MESSAGE_TYPE_PORT_VALUE || data[3] != PORT_PLAYVM)
        {
            return false;
        }

        state = (data[4], data[5]) switch
        {
            (0x01, 0x00) => PlayVmState.Running,
            (0x02, 0x00) => PlayVmState.Stopping,
            (0x00, 0x01) => PlayVmState.Stopped,
            (0x03, 0x01) => PlayVmState.Executing,
            _ => PlayVmState.Unknown,
        };
        return true;
    }

    // - output / HUB LED colors
    public const byte HUB_LED_MODE_COLOR = 0x00;
    public const byte HUB_LED_MODE_RGB = 0x01;

    public const byte HUB_LED_COLOR_NONE = 0x00;
    public const byte HUB_LED_COLOR_PINK = 0x01;
    public const byte HUB_LED_COLOR_MAGENTA = 0x02;
    public const byte HUB_LED_COLOR_BLUE = 0x03;
    public const byte HUB_LED_COLOR_LIGHT_BLUE = 0x04;
    public const byte HUB_LED_COLOR_CYAN = 0x05;
    public const byte HUB_LED_COLOR_GREEN = 0x06;
    public const byte HUB_LED_COLOR_YELLOW = 0x07;
    public const byte HUB_LED_COLOR_ORANGE = 0x08;
    public const byte HUB_LED_COLOR_RED = 0x09;
    public const byte HUB_LED_COLOR_WHITE = 0xA;

    // 6LEDS port 
    public const byte PORT_6LEDS_ALL_LIGHTS = 0x3F; // bits 0-5, one per LED

    // Hub Property Message(s)
    public const byte HUB_PROPERTY_FW_VERSION = 0x03;
    public const byte HUB_PROPERTY_HW_VERSION = 0x04;
    public const byte HUB_PROPERTY_VOLTAGE = 0x06;

    //  - hub Property Operations
    public const byte HUB_PROPERTY_OPERATION_UPDATE = 0x06;

    // input command (single)
    public const byte PORT_INPUT_COMMAND = 0x41;

    public const byte PORT_VALUE_NOTIFICATION_DISABLED = 0x00;
    public const byte PORT_VALUE_NOTIFICATION_ENABLED = 0x01;

    public const byte FEEDBACK_ACTION_NO_ACTION = 0x00;
    public const byte FEEDBACK_ACTION_ACTION_COMPLETION = 0x01;
    public const byte FEEDBACK_ACTION_ACTION_START = 0x10;
    public const byte FEEDBACK_ACTION_BOTH = 0x11;

    public const byte HUB_EVENT_DETACHED = 0x00;
    public const byte HUB_EVENT_ATTACHED = 0x01;
    public const byte HUB_EVENT_ATTACHED_VIRTUAL = 0x02;

    // remote controller
    public const byte REMOTE_MODE_KEYS = 0x04;
    public const byte REMOTE_BUTTONS_LEFT = 0x00;
    public const byte REMOTE_BUTTONS_RIGHT = 0x01;

    // conversion methods
    public static void ToBytes(int value, out byte b0, out byte b1, out byte b2, out byte b3)
    {
        b0 = (byte)(value & 0xff);
        b1 = (byte)((value >> 8) & 0xff);
        b2 = (byte)((value >> 16) & 0xff);
        b3 = (byte)((value >> 24) & 0xff);
    }

    public static byte ToByte(int value) => (byte)(value & 0xFF);
    public static byte ToByte(Half value) => ToByte((int)value);

    public static short ToInt16(byte[] value, int startIndex) => ToInt16(value.AsSpan(startIndex));
    public static int ToInt32(byte[] value, int startIndex) => ToInt32(value.AsSpan(startIndex));

    public static short ToInt16(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadInt16LittleEndian(value);
    public static int ToInt32(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadInt32LittleEndian(value);
    public static ushort ToUInt16(ReadOnlySpan<byte> value) => BinaryPrimitives.ReadUInt16LittleEndian(value);

    /// <summary>
    /// Normalize the angle to the range [-180, 179] degrees.
    /// </summary>
    public static int NormalizeAngle(int angle) => ((angle + 180) % 360 + 360) % 360 - 180;

    public static string GetVersionString(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return string.Empty;
        }

        var v0 = data[0];
        var v1 = data[1];
        var v2 = data[2];
        var v3 = data[3];

        var major = v3 >> 4;
        var minor = v3 & 0xf;
        var bugfix = ((v2 >> 4) * 10) + (v2 & 0xf);
        var build = ((v1 >> 4) * 1000) + ((v1 & 0xf) * 100) + ((v0 >> 4) * 10) + (v0 & 0xf);

        return $"{major}.{minor}.{bugfix}.{build}";
    }

    // message builders
    public static byte[] BuildPortInputFormatSetup(byte portId, byte portMode, int interval = 2, byte notification = PORT_VALUE_NOTIFICATION_ENABLED)
    {
        // Message Type - Port Input Format Setup (Single) [0x41]
        ToBytes(interval, out var i0, out var i1, out var i2, out var i3);
        return [0x0a, 0x00, PORT_INPUT_COMMAND, portId, portMode, i0, i1, i2, i3, notification];
    }

    public static byte[] BuildPortOutput_LedMask(byte portId, byte portMode, byte ledMask, byte value)
        // Message Type - Port Output Command [0x81] | Write Direct
        => [9, 0x00, PORT_OUTPUT_COMMAND, portId, FEEDBACK_ACTION_BOTH,
            PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, portMode, ledMask, value];

    public static byte[] BuildPortOutput_DirectMode(byte portId, byte mode, byte value)
        // Message Type - Port Output Command [0x81] | Write Direct
        => [8, 0x00, PORT_OUTPUT_COMMAND, portId, FEEDBACK_ACTION_BOTH,
                PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, mode, value];

    public static byte[] BuildPortOutput_GotoAbsPosition(byte portId, int servoValue, byte servoSpeed, byte power = 0x64, byte endState = 0x7e)
    {
        // Message Type - Port Output Command [0x81] | Write Direct
        ToBytes(servoValue, out var a0, out var a1, out var a2, out var a3);
        return [0x0e, 0x00, PORT_OUTPUT_COMMAND, portId, FEEDBACK_ACTION_BOTH, 0x0d, a0, a1, a2, a3, servoSpeed, power, endState, 0x00];
    }

    public static byte[] BuildPortOutput_PlayVm(int speedValue = 0, int servoValue = 0, byte vmCmd = PLAYVM_LIGHTS_OFF_OFF)
    {
        var speedRaw = ToByte(speedValue);
        var steeringRaw = ToByte(servoValue);
        return [13, 0x00, PORT_OUTPUT_COMMAND, PORT_PLAYVM, FEEDBACK_ACTION_BOTH,
                PORT_OUTPUT_SUBCOMMAND_WRITE_DIRECT, PORT_MODE_0, 0x03, 0x00, speedRaw, steeringRaw, vmCmd, 0x00];
    }
}
