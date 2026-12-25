using System.Linq;
using MorseCode.Controls.ViewModels;
using MorseCode.Mvvm;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Collections;
using SodaFlow.Functional;

namespace MorseCode.Toolkit.Samples.Workbench;

/// <summary>
///     The view model of the main window. It turns the range that the list reports into the rows
///     for that range, and it builds a view model only for those rows.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IWorkbenchViewModel does not say how this class builds the rows.
internal sealed class WorkbenchViewModel : ViewModelBase, IWorkbenchViewModel
{
    private WorkbenchViewModel(
        ViewModelBase viewModelBase,
        int totalCount,
        IVirtualItemsSource source,
        IBindableAction jump,
        IOneWayBindableValue<int> builtRows,
        IOneWayBindableValue<int> aliveRows)
        : base(viewModelBase: viewModelBase)
    {
        this.TotalCount = totalCount;
        this.Source = source;
        this.Jump = jump;
        this.BuiltRows = builtRows;
        this.AliveRows = aliveRows;
    }

    /// <inheritdoc />
    public int TotalCount { get; }

    /// <inheritdoc />
    public IVirtualItemsSource Source { get; }

    /// <inheritdoc />
    public IBindableAction Jump { get; }

    /// <inheritdoc />
    public IOneWayBindableValue<int> BuiltRows { get; }

    /// <inheritdoc />
    public IOneWayBindableValue<int> AliveRows { get; }

    /// <summary>
    ///     Makes the view model.
    /// </summary>
    /// <param name="bindingScheduler">The scheduler for the bindable values.</param>
    /// <param name="tracker">The tracker that counts the row view models.</param>
    /// <param name="totalCount">The number of items in the collection.</param>
    /// <param name="retainedBeyondTheView">
    ///     The number of row view models to keep for keys that left the range.
    /// </param>
    /// <returns>The view model.</returns>
    public static IWorkbenchViewModel Create(
        IBindingScheduler bindingScheduler,
        IRowTracker tracker,
        int totalCount,
        int retainedBeyondTheView) =>
        Transaction.Run(
            f: () =>
                CreateBase(
                    bindingScheduler: bindingScheduler,
                    continuation: (output, construct) =>
                    {
                        ReactiveCollection<int, RowId, RowState> collection =
                            ReactiveCollection<int, RowId, RowState>.Create(
                                keySelector: static id => id.Number,
                                initialItems:
                                [
                                    .. Enumerable.Range(start: 0, count: totalCount)
                                        .Select(
                                            selector: static number =>
                                                new Item<RowId, RowState>(
                                                    identity: new RowId(Number: number),
                                                    state: new RowState(Title: $"Item {number:N0}")))
                                ],
                                Stream.CreateSink<CollectionEdit<int, RowId, RowState>>());

                        // The jump asks for a position far down the list. The request is a value, thus it
                        // is not lost when it comes before the window binds.
                        int jumpTarget = totalCount - totalCount / 10;
                        StreamSink<Unit> jumpFiringsStreamSink = Stream.CreateSink<Unit>();

                        IBindableAction jump =
                            output.BindableFactory.CreateBindableAction(firingsStreamSink: jumpFiringsStreamSink);

                        // The source builds a row for each position that the list reports, and it releases
                        // the rows with the view model.
                        IVirtualItemsSource source =
                            output.CreateVirtualItemsSource(
                                collection: collection,
                                project: number =>
                                    RowViewModel.Create(
                                        bindingScheduler: bindingScheduler,
                                        tracker: tracker,
                                        position: number,
                                        stateCell: collection.StateCell(key: number)),
                                onEvicted: static row => row.Dispose(),
                                scrollRequestsStream: jumpFiringsStreamSink.Map(f: _ => jumpTarget),
                                retainedBeyondTheView: retainedBeyondTheView);

                        IOneWayBindableValue<int> builtRows =
                            output.BindableFactory.CreateOneWay(cell: tracker.BuiltCell);

                        IOneWayBindableValue<int> aliveRows =
                            output.BindableFactory.CreateOneWay(cell: tracker.AliveCell);

                        return construct.Construct(
                            constructor: viewModelBase =>
                                new WorkbenchViewModel(
                                    viewModelBase: viewModelBase,
                                    totalCount: totalCount,
                                    source: source,
                                    jump: jump,
                                    builtRows: builtRows,
                                    aliveRows: aliveRows));
                    }));

    private sealed record RowId(int Number);
}
