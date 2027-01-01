using System;
using System.Collections.Generic;
using Autofac;
using Autofac.Extensions.DependencyInjection;
using BrickController2.Extensions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Hosting;
using Xunit;

namespace BrickController2.Tests.Extensions;

public class MauiAppBuilderExtensionsTests
{
    private sealed class CollectingProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CollectingLogger(this);

        public void Dispose()
        {
        }

        private sealed class CollectingLogger(CollectingProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => owner.Messages.Add(formatter(state, exception));
        }
    }

    [Fact]
    public void ConfigureLogging_ProviderRegisteredInAutofacContainer_ReceivesLoggerOutput()
    {
        // Arrange: the same wiring as the app heads (Autofac container, provider registered in it)
        var provider = new CollectingProvider();
        var builder = MauiApp.CreateBuilder();
        builder.ConfigureLogging();
        builder.ConfigureContainer(new AutofacServiceProviderFactory(), autofac =>
            autofac.RegisterInstance(provider).As<ILoggerProvider>());

        // Act
        using var app = builder.Build();
        app.Services.GetRequiredService<ILogger<MauiAppBuilderExtensionsTests>>().LogWarning("hello");

        // Assert
        provider.Messages.Should().Contain("hello");
    }
}
