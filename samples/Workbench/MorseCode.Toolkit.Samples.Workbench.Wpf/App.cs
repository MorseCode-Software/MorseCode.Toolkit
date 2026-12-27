using System;
using System.Windows;

namespace MorseCode.Toolkit.Samples.Workbench.Wpf;

/// <summary>
///     The application. It builds the view model with the function that it receives, gives the view
///     model to the window as its data context, and releases the view model when the application
///     exits.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of Application does not say what this class shows.
internal sealed class App : Application
{
    private readonly Func<IWorkbenchViewModel> createViewModel;

    /// <summary>
    ///     Makes the application.
    /// </summary>
    /// <param name="createViewModel">The function that builds the view model of the main window.</param>
    // ReSharper disable once InheritdocConsiderUsage - The summary of the base constructor does not say what this one takes.
    public App(Func<IWorkbenchViewModel> createViewModel) => this.createViewModel = createViewModel;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e: e);

        IWorkbenchViewModel viewModel = this.createViewModel();

        // The view model holds subscriptions into the FRP graph, and the code that built it releases it.
        this.Exit += (_, _) => viewModel.Dispose();

        new MainWindow { DataContext = viewModel }.Show();
    }
}
