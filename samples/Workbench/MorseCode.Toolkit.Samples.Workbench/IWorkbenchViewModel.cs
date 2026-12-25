using MorseCode.Controls.ViewModels;
using MorseCode.Mvvm;
using SodaFlow.Bindable.ObjectModel;

namespace MorseCode.Toolkit.Samples.Workbench;

/// <summary>
///     What the main window shows: a long list, and the counts of the row view models.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IViewModel does not say what the main window shows.
internal interface IWorkbenchViewModel : IViewModel
{
    /// <summary>
    ///     Gets the number of positions in the whole list.
    /// </summary>
    int TotalCount { get; }

    /// <summary>
    ///     Gets the action that asks the list to scroll far down. The button of the window runs it.
    /// </summary>
    IBindableAction Jump { get; }

    /// <summary>
    ///     Gets the source that the list binds to. It has the rows and the scroll request for the
    ///     list, and it receives the reports of the list.
    /// </summary>
    IVirtualItemsSource Source { get; }

    /// <summary>
    ///     Gets the number of row view models built, from the start.
    /// </summary>
    IOneWayBindableValue<int> BuiltRows { get; }

    /// <summary>
    ///     Gets the number of row view models that are not yet disposed.
    /// </summary>
    IOneWayBindableValue<int> AliveRows { get; }
}
