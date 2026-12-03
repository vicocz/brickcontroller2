using BrickController2.DeviceManagement.Lego;
using FluentAssertions;
using System;
using Xunit;

namespace BrickController2.Tests.DeviceManagement.Lego;

public class StepperOutputsTests
{
    private static readonly Half Full = (Half)100;

    [Fact]
    public void TryGetPendingSteps_NoInput_ReturnsFalse()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        var result = stepper.TryGetPendingSteps(0, out var steps);

        // Assert
        result.Should().BeFalse();
        steps.Should().Be(0);
    }

    [Fact]
    public void SetInput_PositiveFullValue_RequestsOneStep()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(1, Full);

        // Assert
        stepper.TryGetPendingSteps(1, out var steps).Should().BeTrue();
        steps.Should().Be(1);
    }

    [Fact]
    public void SetInput_NegativeFullValue_RequestsMinusOneStep()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, -Full);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps).Should().BeTrue();
        steps.Should().Be(-1);
    }

    [Fact]
    public void SetInput_RepeatedFullValue_RequestsSingleStep()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, Full);
        stepper.SetInput(0, Full);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps).Should().BeTrue();
        steps.Should().Be(1);
    }

    [Fact]
    public void SetInput_PressReleasePress_RequestsTwoSteps()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, Full);
        stepper.SetInput(0, Half.Zero);
        stepper.SetInput(0, Full);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps).Should().BeTrue();
        steps.Should().Be(2);
    }

    [Fact]
    public void SetInput_PartialValue_NoStepRequested()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, (Half)50);

        // Assert
        stepper.TryGetPendingSteps(0, out _).Should().BeFalse();
    }

    [Fact]
    public void SetInput_PartialReleaseThenFull_RequestsSingleStep()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, (Half)100);
        stepper.SetInput(0, (Half)99);
        stepper.SetInput(0, (Half)100);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps).Should().BeTrue();
        steps.Should().Be(1);
    }

    [Fact]
    public void SetInput_PartialReleaseNeutralThenFull_RequestsTwoSteps()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, (Half)100);
        stepper.SetInput(0, (Half)99);
        stepper.SetInput(0, Half.Zero);
        stepper.SetInput(0, (Half)100);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps).Should().BeTrue();
        steps.Should().Be(2);
    }

    [Fact]
    public void SetInput_DifferentChannels_AreIndependent()
    {
        // Arrange
        var stepper = new StepperOutputs(3);

        // Act
        stepper.SetInput(0, Full);
        stepper.SetInput(2, -Full);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps0).Should().BeTrue();
        steps0.Should().Be(1);
        stepper.TryGetPendingSteps(1, out _).Should().BeFalse();
        stepper.TryGetPendingSteps(2, out var steps2).Should().BeTrue();
        steps2.Should().Be(-1);
    }

    [Fact]
    public void Commit_PendingSteps_NoLongerPending()
    {
        // Arrange
        var stepper = new StepperOutputs(3);
        stepper.SetInput(0, Full);
        stepper.TryGetPendingSteps(0, out var steps);

        // Act
        stepper.Commit(0, steps);

        // Assert
        stepper.TryGetPendingSteps(0, out _).Should().BeFalse();
    }

    [Fact]
    public void Reset_AfterSteps_StartsFromZero()
    {
        // Arrange
        var stepper = new StepperOutputs(3);
        stepper.SetInput(2, Full);
        stepper.TryGetPendingSteps(2, out var steps);
        stepper.Commit(2, steps);

        // Act
        stepper.Reset(2);
        stepper.SetInput(2, Full);

        // Assert
        stepper.TryGetPendingSteps(2, out var newSteps).Should().BeTrue();
        newSteps.Should().Be(1);
    }

    [Fact]
    public void Reset_WhileInputHeld_NextFullValueRequestsStep()
    {
        // Arrange
        var stepper = new StepperOutputs(3);
        stepper.SetInput(0, Full);

        // Act
        stepper.Reset(0);
        stepper.SetInput(0, Full);

        // Assert
        stepper.TryGetPendingSteps(0, out var steps).Should().BeTrue();
        steps.Should().Be(1);
    }

    [Fact]
    public void ResetAll_AfterSteps_NothingPending()
    {
        // Arrange
        var stepper = new StepperOutputs(3);
        stepper.SetInput(0, Full);
        stepper.SetInput(1, -Full);

        // Act
        stepper.ResetAll();

        // Assert
        stepper.TryGetPendingSteps(0, out _).Should().BeFalse();
        stepper.TryGetPendingSteps(1, out _).Should().BeFalse();
    }

    [Fact]
    public void Constructor_ZeroChannels_Throws()
    {
        // Act
        var act = () => new StepperOutputs(0);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
