using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using MorseCode.Controls.UI.Avalonia.Tests;

[assembly: AvaloniaTestApplication(appBuilderEntryPointType: typeof(TestApplication))]

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     The application that the tests run in, with no screen. It has the Fluent
///     theme, thus a combo box has its usual template.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of Application does not say what the tests need.
internal sealed class TestApplication : Application
{
    /// <summary>
    ///     Builds the application. Avalonia.Headless finds this method by its name.
    /// </summary>
    /// <returns>The builder of the application, on the headless platform.</returns>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApplication>()
#if NET9_0
            // The font that Avalonia 11 uses in place of a true one makes the default placeholder 12 pixels
            // high. With placeholders so low, the scroll area gets so short that Avalonia moves a scroll near
            // the end back. Avalonia 12 does the same at that height, but its font gives 16 pixels, and a
            // true font gives 19 in each version. Thus, these tests draw with Skia.
            .UseSkia()
            .UseHeadless(opts: new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
#else
            .UseHeadless(opts: new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
#endif

    /// <summary>
    ///     Runs a test on the user interface thread of the headless application.
    /// </summary>
    /// <param name="test">The test.</param>
    /// <returns>The task of the test.</returns>
    public static Task Run(Func<Task> test) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(assembly: typeof(TestApplication).Assembly)
            .Dispatch(
                action: async () =>
                {
                    await test();

                    return true;
                },
                cancellationToken: CancellationToken.None);

    /// <inheritdoc />
    public override void Initialize() => this.Styles.Add(item: new FluentTheme());
}
