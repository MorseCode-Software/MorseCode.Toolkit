using System;
using System.Collections.Generic;
using System.Linq;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using MorseCode.Mvvm;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Collections;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     The view model that the documentation of <see cref="VirtualizingItemsControl" /> describes, on a
///     real SodaFlow collection. The source comes from <c>CreateVirtualItemsSource</c>, which slices the
///     collection with the range that the view reports and maps each key in the slice to a row.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IVirtualItemsSource does not say what this model builds.
internal sealed class RecipeModel : IVirtualItemsSource, IDisposable
{
    // A control that asks for rows without end is a defect. More values than this stop the test.
    private const int RowsValuesLimit = 200;

    private readonly StreamSink<CollectionEdit<int, RecipeId, RecipeState>> editsStreamSink =
        Stream.CreateSink<CollectionEdit<int, RecipeId, RecipeState>>();

    private readonly IVirtualItemsSource<VirtualRow> source;
    private readonly ViewModelBase viewModel;

    // SodaFlow holds a listener weakly, so this field keeps the listener alive.
    private readonly IListener rowsListener;

    /// <summary>
    ///     Makes the model.
    /// </summary>
    /// <param name="total">The number of items in the collection.</param>
    /// <param name="retainedBeyondTheView">
    ///     The number of keys that left the slice, for which the map keeps a row.
    /// </param>
    public RecipeModel(int total, int retainedBeyondTheView)
    {
        ReactiveCollection<int, RecipeId, RecipeState> collection =
            ReactiveCollection<int, RecipeId, RecipeState>.Create(
                keySelector: static id => id.Value,
                initialItems:
                [
                    .. Enumerable.Range(start: 0, count: total)
                        .Select(
                            selector: static key =>
                                new Item<RecipeId, RecipeState>(
                                    identity: new RecipeId(Value: key),
                                    state: new RecipeState(Revision: 0)))
                ],
                this.editsStreamSink);

        // The view model asks for a scroll with the action. The request is a value, thus a request that
        // comes before the view binds is still there when it binds. The view reports the position that
        // it handled, and that report clears the request. The base view model owns the source, and it
        // releases the rows when the model is disposed of.
        (this.viewModel, this.source, this.ScrollTo) =
            ViewModelBase.CreateBase(
                bindingScheduler: BindingScheduler.Immediate,
                continuation: (output, construct) =>
                {
                    StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

                    IVirtualItemsSource<VirtualRow> made =
                        output.CreateVirtualItemsSource(
                            collection: collection,
                            project: key =>
                            {
                                this.Built.Add(item: key);

                                return new VirtualRow(Position: key);
                            },
                            onEvicted: row => this.Evicted.Add(item: row.Position),
                            scrollRequestsStream: requestsStreamSink,
                            retainedBeyondTheView: retainedBeyondTheView);

                    IBindableAction<int> scrollTo =
                        output.BindableFactory.CreateBindableAction(firingsStreamSink: requestsStreamSink);

                    return construct.Construct(constructor: viewModelBase => (viewModelBase, made, scrollTo));
                });

        this.rowsListener = this.source.Rows.Cell.Updates().Listen(handler: _ => this.CountRows());
    }

    /// <inheritdoc />
    public IOneWayBindableValue<VirtualRows> Rows => this.source.Rows;

    /// <inheritdoc />
    public IBindableAction<ReportedRange> RangeReported => this.source.RangeReported;

    /// <inheritdoc />
    public IOneWayBindableValue<Maybe<ScrollRequest>> ScrollRequest => this.source.ScrollRequest;

    /// <inheritdoc />
    public IBindableAction<ScrollRequest> ScrollHandled => this.source.ScrollHandled;

    /// <summary>
    ///     Gets the rows at the positions that show, as the view model reads them from its source.
    /// </summary>
    public Cell<IReadOnlyList<VirtualRow>> VisibleRowsCell => this.source.VisibleRowsCell;

    /// <summary>
    ///     Gets how much of the first and of the last of the <see cref="VisibleRowsCell" /> shows, as the
    ///     view model reads the two numbers from its source.
    /// </summary>
    public (double First, double Last) VisibilityAmounts =>
        (this.source.FirstVisibilityAmountCell.Sample(), this.source.LastVisibilityAmountCell.Sample());

    /// <summary>
    ///     Gets the action that asks the view to scroll to a position.
    /// </summary>
    public IBindableAction<int> ScrollTo { get; }

    /// <summary>
    ///     Gets the key of each row that the map built, in sequence.
    /// </summary>
    public List<int> Built { get; } = [];

    /// <summary>
    ///     Gets the key of each row that the map released, in sequence.
    /// </summary>
    public List<int> Evicted { get; } = [];

    /// <summary>
    ///     Gets the number of values of the rows that the model sent after it was made. The model must
    ///     send one value for one change of the view or of the collection. A control that reports an
    ///     incorrect range makes the model send more.
    /// </summary>
    public int RowsValues { get; private set; }

    /// <summary>
    ///     Adds an item at the end of the collection.
    /// </summary>
    /// <param name="key">The key of the item.</param>
    public void Add(int key) =>
        this.editsStreamSink.Send(
            value: CollectionEdit<int, RecipeId, RecipeState>.Add(
                new Item<RecipeId, RecipeState>(
                    identity: new RecipeId(Value: key),
                    state: new RecipeState(Revision: 0))));

    /// <summary>
    ///     Removes an item from the collection.
    /// </summary>
    /// <param name="key">The key of the item.</param>
    public void Remove(int key) =>
        this.editsStreamSink.Send(value: CollectionEdit<int, RecipeId, RecipeState>.Remove(key));

    /// <summary>
    ///     Changes the state of an item. The key and the position of the item stay.
    /// </summary>
    /// <param name="key">The key of the item.</param>
    public void Update(int key) =>
        this.editsStreamSink.Send(
            value: CollectionEdit<int, RecipeId, RecipeState>.Update(
                key: key,
                transform: static state => new RecipeState(Revision: state.Revision + 1)));

    /// <inheritdoc />
    public void Dispose()
    {
        this.rowsListener.Dispose();
        this.viewModel.Dispose();
    }

    private void CountRows()
    {
        this.RowsValues++;

        if (this.RowsValues > RowsValuesLimit)
        {
            throw new InvalidOperationException(
                message: $"The model sent the rows more than {RowsValuesLimit} times. The view asks without end.");
        }
    }

    private sealed record RecipeId(int Value);

    private sealed record RecipeState(int Revision);
}
