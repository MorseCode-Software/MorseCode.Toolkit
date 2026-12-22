using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using MorseCode.Controls.UI.Avalonia.Tests;
using TUnit.Core;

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
#if !NET10_0_OR_GREATER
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

    /// <summary>
    ///     Starts the headless application before the first test.
    /// </summary>
    /// <returns>The task of the start.</returns>
    // The start needs a thread of the thread pool, and it holds a lock while it waits for that thread. When
    // a test starts the application, the other tests can block each thread of the pool on that lock, and the
    // test run then stops. TUnit also calls this method in a lock. Thus, the start is in a task of its own,
    // and the tests wait for that task and block no thread.
    [Before(hookType: HookType.TestSession)]
    public static Task Start() =>
        Task.Run(
            action: static () =>
                _ = HeadlessUnitTestSession.GetOrStartForAssembly(assembly: typeof(TestApplication).Assembly));

    /// <inheritdoc />
    public override void Initialize() => this.Styles.Add(item: new FluentTheme());
}
