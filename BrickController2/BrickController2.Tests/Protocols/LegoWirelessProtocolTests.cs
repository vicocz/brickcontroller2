using BrickController2.Protocols;
using FluentAssertions;
using System;
using Xunit;

namespace BrickController2.Tests.Protocols;

public class LegoWirelessProtocolTests
{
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

    [Fact]
    public void PlayVmFrames_Lifecycle_MatchWireFormat()
    {
        // Assert
        LegoWirelessProtocol.PlayVmStop.Should().Equal(0x0A, 0x00, 0x81, 0x36, 0x11, 0x51, 0x00, 0x00, 0x00, 0x00);
        LegoWirelessProtocol.PlayVmStart.Should().Equal(0x08, 0x00, 0x81, 0x36, 0x11, 0x51, 0x00, 0x01);
        LegoWirelessProtocol.PlayVmArm.Should().Equal(0x09, 0x00, 0x81, 0x36, 0x11, 0x51, 0x00, 0x04, 0x01);
        LegoWirelessProtocol.PlayVmStateRequest.Should().Equal(0x05, 0x00, 0x21, 0x36, 0x00);
        LegoWirelessProtocol.HubActionDisconnect.Should().Equal(0x04, 0x00, 0x02, 0x02);
        LegoWirelessProtocol.BuildPlayVmStateSubscribe().Should().Equal(0x0A, 0x00, 0x41, 0x36, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01);
    }

    [Fact]
    public void BuildPortOutput_PlayVm_CalibrationFrames_MatchWireFormat()
    {
        // Act & Assert
        LegoWirelessProtocol.BuildPortOutput_PlayVm(0, 0, LegoWirelessProtocol.PLAYVM_COMMAND)
            .Should().Equal(Convert.FromHexString("0d008136115100030000001000"));
        LegoWirelessProtocol.BuildPortOutput_PlayVm(0, 0, LegoWirelessProtocol.PLAYVM_CALIBRATE_STEERING)
            .Should().Equal(Convert.FromHexString("0d008136115100030000000800"));
    }

    [Theory]
    [InlineData(0x01, 0x00, "Running")]
    [InlineData(0x02, 0x00, "Stopping")]
    [InlineData(0x00, 0x01, "Stopped")]
    [InlineData(0x03, 0x01, "Executing")]
    [InlineData(0x07, 0x07, "Unknown")]
    public void TryParsePlayVmState_PlayVmPortValue_DecodesState(byte a, byte b, string expected)
    {
        // Arrange
        byte[] data = [0x0C, 0x00, 0x45, 0x36, a, b, 0x00, 0x00];

        // Act
        var parsed = LegoWirelessProtocol.TryParsePlayVmState(data, out var state);

        // Assert
        parsed.Should().BeTrue();
        state.ToString().Should().Be(expected);
    }

    [Fact]
    public void TryParsePlayVmState_OtherPortOrTruncated_ReturnsFalse()
    {
        LegoWirelessProtocol.TryParsePlayVmState([0x0C, 0x00, 0x45, 0x34, 0x01, 0x00], out _).Should().BeFalse();
        LegoWirelessProtocol.TryParsePlayVmState([0x05, 0x00, 0x45, 0x36, 0x01], out _).Should().BeFalse();
        LegoWirelessProtocol.TryParsePlayVmState([0x0C, 0x00, 0x82, 0x36, 0x01, 0x00], out _).Should().BeFalse();
    }
}