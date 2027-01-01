using Microsoft.Extensions.Logging;
using Microsoft.Maui.Hosting;

namespace BrickController2.Extensions;

public static class MauiAppBuilderExtensions
{
    public static MauiAppBuilder ConfigureSymbolFonts(this MauiAppBuilder builder) => builder.ConfigureFonts(fonts =>
    {
        // source: https://github.com/google/material-design-icons/blob/master/font/MaterialIconsOutlined-Regular.otf
        fonts.AddFont("MaterialIconsOutlined-Regular.otf", "Icons");
    });

    /// <summary>
    /// Configures the <see cref="ILogger{TCategoryName}"/> pipeline of the app.
    /// MAUI registers a no-op logger factory unless <c>builder.Logging</c> is touched, so without this call
    /// every <see cref="ILogger"/> message is dropped and additional <see cref="ILoggerProvider"/>s
    /// registered in the container would never be asked for a logger.
    /// In DEBUG builds the messages also go to the debugger output (minimum level Debug);
    /// Release builds keep the default level and add no provider of their own.
    /// </summary>
    public static MauiAppBuilder ConfigureLogging(this MauiAppBuilder builder)
    {
#if DEBUG
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddDebug();
#endif
        // Accessing builder.Logging (even without a provider) makes MAUI build a real LoggerFactory.
        _ = builder.Logging;
        return builder;
    }
}
