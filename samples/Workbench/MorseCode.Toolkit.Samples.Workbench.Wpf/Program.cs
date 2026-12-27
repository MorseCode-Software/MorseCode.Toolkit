using System;
using SodaFlow.Bindable.ObjectModel;

namespace MorseCode.Toolkit.Samples.Workbench.Wpf;

/// <summary>
///     The entry point of the application.
/// </summary>
file static class Program
{
    /// <summary>
    ///     Starts the application.
    /// </summary>
    [STAThread]
    public static void Main() =>
        new App(
                // The scheduler is the one of the user interface thread. WPF gives that thread its
                // synchronization context when the application runs, and the application calls this
                // function after that.
                createViewModel: static () =>
                    CompositionRoot.CreateViewModel(
                        bindingScheduler: SynchronizationContextBindingScheduler.Capture()))
            .Run();
}
