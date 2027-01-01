// Unit tests of the settings related registration helpers of the DI container builder.
using Autofac;
using BrickController2.Extensions;
using BrickController2.UI.Services.Settings;
using FluentAssertions;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Xunit;

namespace BrickController2.Tests.Extensions;

public class ContainerBuilderExtensionsTests
{
    [Fact]
    public void RegisterSettingsGroupSummary_ProvidesTheSummariesAsCollection_NewInstancePerResolve()
    {
        var builder = new ContainerBuilder();
        builder.RegisterSettingsGroupSummary<FakeSummary>();
        using var container = builder.Build();

        var first = container.Resolve<IEnumerable<ISettingsGroupSummary>>().ToList();
        var second = container.Resolve<IEnumerable<ISettingsGroupSummary>>().ToList();

        first.Should().ContainSingle().Which.GroupId.Should().Be("Fake");
        // one instance per settings page, like the rows
        second.Single().Should().NotBeSameAs(first.Single());
    }

    [Fact]
    public void ResolvingSummaries_WithoutRegistration_YieldsAnEmptyCollection()
    {
        using var container = new ContainerBuilder().Build();

        container.Resolve<IEnumerable<ISettingsGroupSummary>>().Should().BeEmpty();
    }

    /// <summary>
    /// Minimal summary used to check the registration.
    /// </summary>
    private sealed class FakeSummary : ISettingsGroupSummary
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public string GroupId => "Fake";

        public string Summary => "text";

        public void Attach()
        {
        }

        public void Detach()
        {
        }
    }
}
