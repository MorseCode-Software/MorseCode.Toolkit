using SodaFlow;

namespace MorseCode.Toolkit.Samples.Workbench;

/// <summary>
///     The tracker of the row view models. Each count is a fold over the changes that rows send.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IRowTracker does not say how the counts come from the changes.
internal sealed class RowTracker : IRowTracker
{
    private readonly StreamSink<int> changesStreamSink;

    private RowTracker(StreamSink<int> changesStreamSink, Cell<int> builtCell, Cell<int> aliveCell)
    {
        this.changesStreamSink = changesStreamSink;
        this.BuiltCell = builtCell;
        this.AliveCell = aliveCell;
    }

    /// <inheritdoc />
    public Cell<int> BuiltCell { get; }

    /// <inheritdoc />
    public Cell<int> AliveCell { get; }

    /// <summary>
    ///     Makes a tracker with no rows.
    /// </summary>
    /// <returns>The tracker.</returns>
    public static IRowTracker Create() =>
        Transaction.Run(
            f: static () =>
            {
                StreamSink<int> changesStreamSink = Stream.CreateSink<int>();

                return new RowTracker(
                    changesStreamSink: changesStreamSink,
                    builtCell: changesStreamSink.Filter(predicate: static change => change > 0)
                        .Accum(initialState: 0, f: static (change, total) => total + change),
                    aliveCell: changesStreamSink.Accum(initialState: 0, f: static (change, total) => total + change));
            });

    /// <inheritdoc />
    public void RowBuilt() => this.Post(change: 1);

    /// <inheritdoc />
    public void RowReleased() => this.Post(change: -1);

    // A map builds a row inside a transaction, and a send is not legal there. Thus, the change goes
    // out when that transaction closes.
    private void Post(int change) => Transaction.Post(action: () => this.changesStreamSink.Send(value: change));
}
