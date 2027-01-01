using Autofac;
using Autofac.Builder;
using BrickController2.DeviceManagement;
using BrickController2.PlatformServices.BluetoothLE;
using BrickController2.PlatformServices.InputDevice;
using BrickController2.PlatformServices.InputDeviceService;
using BrickController2.UI.Services.Settings;

namespace BrickController2.Extensions;

public static class ContainerBuilderExtensions
{
    /// <summary>
    /// Register <typeparamref name="TManager"/> as implementation of <see cref="IBluetoothLEDeviceManager"/> in order to use it for device discovery
    /// </summary>
    /// <param name="builder">DI container builder</param>
    /// <returns>Registration builder in order to allow additional registration, such as .As<>()</returns>
    public static IRegistrationBuilder<TManager, ConcreteReflectionActivatorData, SingleRegistrationStyle> RegisterDeviceManager<TManager>(this ContainerBuilder builder)
        where TManager : class, IBluetoothLEDeviceManager
        => builder.RegisterType<TManager>().As<IBluetoothLEDeviceManager>().SingleInstance();

    /// <summary>
    /// Register <typeparamref name="TItem"/> as a row of the settings page (<see cref="ISettingsItem"/>).
    /// A new instance is created per settings page, so the rows live as long as the page.
    /// </summary>
    /// <param name="builder">DI container builder</param>
    /// <returns>Registration builder in order to allow additional registration</returns>
    public static IRegistrationBuilder<TItem, ConcreteReflectionActivatorData, SingleRegistrationStyle> RegisterSettingsItem<TItem>(this ContainerBuilder builder)
        where TItem : class, ISettingsItem
        => builder.RegisterType<TItem>().As<ISettingsItem>().InstancePerDependency();

    /// <summary>
    /// Register <typeparamref name="TSummary"/> as the one-line summary of a settings group (<see cref="ISettingsGroupSummary"/>).
    /// A new instance is created per settings page, like the rows.
    /// </summary>
    /// <param name="builder">DI container builder</param>
    /// <returns>Registration builder in order to allow additional registration</returns>
    public static IRegistrationBuilder<TSummary, ConcreteReflectionActivatorData, SingleRegistrationStyle> RegisterSettingsGroupSummary<TSummary>(this ContainerBuilder builder)
        where TSummary : class, ISettingsGroupSummary
        => builder.RegisterType<TSummary>().As<ISettingsGroupSummary>().InstancePerDependency();

    /// <summary>
    /// Register device of <typeparamref name="TDevice"/> type as a keyed service with its DeviceType.
    /// </summary>
    /// <returns>Registration instance to suppport fluent API</returns>
    internal static ContainerBuilder RegisterDevice<TDevice>(this ContainerBuilder builder, DeviceType deviceType)
        where TDevice : Device
    {
        // register device as a keyed service with its DeviceType
        builder.RegisterType<TDevice>().Keyed<Device>(deviceType);
        return builder;
    }

    /// <summary>
    /// Register input device service of <typeparamref name="TInputDeviceService"/> type.
    /// </summary>
    /// <returns>Registration instance to support fluent API</returns>
    internal static IRegistrationBuilder<TInputDeviceService, ConcreteReflectionActivatorData, SingleRegistrationStyle> RegisterInputDeviceService<TInputDeviceService>(this ContainerBuilder builder)
        where TInputDeviceService : IInputDeviceService, IStartable
    {
        return builder.RegisterType<TInputDeviceService>()
            .As<IInputDeviceService>()
            .As<IStartable>()
            .SingleInstance(); // ensure it's started as soon as the container is built in Autofac
    }

    /// <summary>
    /// Register input device service of <typeparamref name="TInputDeviceService"/> type.
    /// </summary>
    /// <returns>Registration instance to support fluent API</returns>
    internal static ContainerBuilder RegisterInputDeviceService<TInputDeviceService, TInputDevice>(this ContainerBuilder builder)
        where TInputDeviceService : IInputDeviceService<TInputDevice>, IStartable
        where TInputDevice : class, IInputDevice
    {
        RegisterInputDeviceService<TInputDeviceService>(builder)
            .As<IInputDeviceService<TInputDevice>>();
        return builder;
    }
}
