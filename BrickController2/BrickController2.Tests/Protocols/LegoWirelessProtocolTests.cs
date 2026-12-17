using BrickController2.Protocols;
using FluentAssertions;
using System;
using Xunit;
using static BrickController2.Protocols.LegoWirelessProtocol;

namespace BrickController2.Tests.Protocols;

public class LegoWirelessProtocolTests
{
    [Fact]
    public void BuildPlayVmFrames_DefaultInputs_MatchWireFormat()
    {
        // Arrange
        string[] expected = ["0A004136000100000001", "0500213600", "0A008136115100000000",
            "0800813611510001", "090081361151000401", "0D008136115100030000001000",
            "0D008136115100030000000800", "0D008136115100030000000400", "04000202"];

        // Act
        byte[][] frames = [BuildPlayVmSubscribe(), BuildPlayVmRequest(), BuildPlayVmStop(), BuildPlayVmStart(),
            BuildPlayVmArm(), BuildPlayVmCalibration1(), BuildPlayVmCalibration2(), BuildPlayVmDrive(), BuildHubDisconnect()];

        // Assert
        Array.ConvertAll(frames, frame => Convert.ToHexString(frame)).Should().Equal(expected);
    }

    [Theory]
    [InlineData(-110, -70, 0x19, "9CBA01")]
    [InlineData(110, 70, 2, "644602")]
    [InlineData(0, 0, 4, "000004")]
    public void BuildPlayVmDrive_SignedInputs_EncodesOnlyDriveFlags(int speed, int steering, int flags, string payload)
    {
        // Arrange
        var expected = "0D0081361151000300" + payload + "00";

        // Act
        var frame = BuildPlayVmDrive(speed, steering, (PlayVmDriveFlags)flags);

        // Assert
        Convert.ToHexString(frame).Should().Be(expected);
    }

    [Theory]
    [InlineData("060045360100", "Running")]
    [InlineData("060045360200", "Stopping")]
    [InlineData("060045360001", "Stopped")]
    [InlineData("070045360301FF", "Executing")]
    [InlineData("060045360000", "Unknown")]
    [InlineData("060045340100", null)]
    [InlineData("060082360100", null)]
    [InlineData("0600453601", null)]
    [InlineData("0500453601", null)]
    [InlineData("", null)]
    public void TryDecodePlayVmState_PortValue_ValidatesFrame(string hex, string? expected)
    {
        // Arrange
        var data = Convert.FromHexString(hex);

        // Act
        var valid = TryDecodePlayVmState(data, out var state);

        // Assert
        valid.Should().Be(expected != null);
        state.ToString().Should().Be(expected ?? "Unknown");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(179)]
    [InlineData(-179)]
    [InlineData(-180)]
    [InlineData(90)]
    [InlineData(-90)]
    public void NormalizeAngle_WithinRange_ShouldReturnSameValue(int value)
    {
        var result = LegoWirelessProtocol.NormalizeAngle(value);
        result.Should().Be(value);
    }

    [Theory]
    [InlineData(180, -180)]
    [InlineData(360, 0)]
    [InlineData(540, -180)]
    public void NormalizeAngle_OverPlus180_ShouldReturnNormalizedValue(int input, int expected)
    {
        var result = LegoWirelessProtocol.NormalizeAngle(input);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(-541, 179)]
    [InlineData(-540, -180)]
    [InlineData(-539, -179)]
    [InlineData(-360, 0)]
    [InlineData(-181, 179)]
    public void NormalizeAngle_BelowMinus180_ShouldReturnNormalizedValue(int input, int expected)
    {
        var result = LegoWirelessProtocol.NormalizeAngle(input);
        result.Should().Be(expected);
    }
}