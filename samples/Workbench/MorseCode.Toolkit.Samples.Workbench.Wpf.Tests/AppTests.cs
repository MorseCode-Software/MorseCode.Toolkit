using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using MorseCode.Controls.ViewModels;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Toolkit.Samples.Workbench.Wpf.Tests;

/// <summary>
///     Runs the application with its real window. The test shows that the bindings of the window connect the list,
///     the button, and the header to the view model, and that the application releases the view model when it exits.
/// </summary>
/// <remarks>
///     WPF permits one application for each process, thus one test does all of it. The window shows for a moment.
/// </remarks>
public sealed class AppTests
{
    [Test]
    public async Task TheAppBuildsOnlyTheRowsThatFitAndALongJumpBuildsOnlyTheRowsItReaches()
    {
        IRowTracker tracker = RowTracker.Create();

        (WindowContent start, WindowContent end) = await OnItsOwnThread(test: () => RunApp(tracker: tracker));

        await Assert.That(start.Header).Contains(expected: "500,000");
        await Assert.That(start.Rows).Contains(expected: "Item 0");
        await Assert.That(start.Built).IsGreaterThan(minimum: 0);
        await Assert.That(start.Built).IsLessThan(maximum: 100);

        // The list is at the end of the jump, 450,000 positions from the start, and shows that row. The report of
        // the list cleared the request.
        await Assert.That(end.Rows).Contains(expected: "Item 450,000");
        await Assert.That(end.Offset).IsGreaterThan(minimum: 449_000);
        await Assert.That(end.ScrollRequest).IsEqualTo(expected: Maybe<ScrollRequest>.None);

        // A list that builds a row for each position that it crosses builds far more than a few hundred rows.
        await Assert.That(end.Built).IsGreaterThan(minimum: start.Built);
        await Assert.That(end.Built).IsLessThan(maximum: 300);
        await Assert.That(end.Alive).IsLessThan(maximum: 100);

        // The header follows the two counts.
        await Assert.That(end.Header)
            .Contains(expected: end.Built.ToString(format: "N0", provider: CultureInfo.InvariantCulture));

        await Assert.That(end.Header)
            .Contains(expected: end.Alive.ToString(format: "N0", provider: CultureInfo.InvariantCulture));

        // The application released the view model when it stopped.
        await Assert.That(Transaction.Run(f: tracker.AliveCell.Sample)).IsEqualTo(expected: 0);
    }

    // Runs the application until the test read the window two times: at the start, and after a click on the button.
    private static (WindowContent Start, WindowContent End) RunApp(IRowTracker tracker)
    {
        App app =
            new(
                createViewModel: () =>
                    WorkbenchViewModel.Create(
                        bindingScheduler: SynchronizationContextBindingScheduler.Capture(),
                        tracker: tracker,
                        totalCount: 500_000,
                        retainedBeyondTheView: 16));

        // The dispatcher runs this after the start of the application, which has a higher priority.
        DispatcherOperation<(WindowContent, WindowContent)> steps =
            app.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    try
                    {
                        return Steps(app: app, tracker: tracker);
                    }
                    finally
                    {
                        app.Shutdown();
                    }
                },
                priority: DispatcherPriority.ApplicationIdle);

        app.Run();

        return steps.Task.GetAwaiter().GetResult();
    }

    private static (WindowContent Start, WindowContent End) Steps(Application app, IRowTracker tracker)
    {
        if (app.MainWindow is not MainWindow { DataContext: IWorkbenchViewModel viewModel } window)
        {
            throw new InvalidOperationException(message: "The application has no window with a view model.");
        }

        Settle(window: window);
        WindowContent start = WindowContent.Read(window: window, viewModel: viewModel, tracker: tracker);

        // The automation of WPF clicks the button, as a screen reader does. The click runs the action of the view
        // model, the view model asks for the scroll, and the list scrolls.
        IInvokeProvider button = new ButtonAutomationPeer(owner: window.JumpButton);
        button.Invoke();
        Settle(window: window);

        return (start, WindowContent.Read(window: window, viewModel: viewModel, tracker: tracker));
    }

    // Each pass waits until the dispatcher has nothing left to do. A scroll, the report of the list, and the rows that
    // answer it can each be work for the next pass.
    private static void Settle(UIElement window)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            window.UpdateLayout();
            window.Dispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle);
        }
    }

    // WPF needs a thread in a single-threaded apartment, and the threads of the tests are not in one. The application
    // stops its dispatcher when it exits. The last step also stops it after a test that failed before that.
    private static Task<T> OnItsOwnThread<T>(Func<T> test)
    {
        TaskCompletionSource<T> finished = new(creationOptions: TaskCreationOptions.RunContinuationsAsynchronously);

        Thread thread =
            new(
                start: () =>
                {
                    try
                    {
                        finished.SetResult(result: test());
                    }
                    catch (Exception exception)
                    {
                        finished.SetException(exception: exception);
                    }
                    finally
                    {
                        Dispatcher.CurrentDispatcher.InvokeShutdown();
                    }
                }) { IsBackground = true };

        thread.SetApartmentState(state: ApartmentState.STA);
        thread.Start();

        return finished.Task;
    }
}
