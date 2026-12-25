using System;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Collections;
using SodaFlow.Functional;

namespace MorseCode.Controls.ViewModels;

/// <summary>
///     Makes the bindables that ask a list control to scroll to a position.
/// </summary>
internal static class ScrollRequestExtensions
{
    /// <summary>
    ///     Makes the bindables that ask a list control to scroll to a position, and that receive
    ///     the report that it did.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The request is none at first. Each position on <paramref name="requestsStream" /> makes it
    ///         a request for that position, with the next number. The control reports the request
    ///         that it handled, and that clears the request only if the request is still that one.
    ///         Thus, a request that the view model makes before the view binds is still there when
    ///         the view binds. A newer request that comes while a report is on its way is not
    ///         cleared, also when it asks for the same position. Use a bindable action to fire
    ///         <paramref name="requestsStream" />.
    ///     </para>
    /// </remarks>
    /// <param name="bindableFactory">
    ///     The factory that makes the values. A view model gets it from <c>IOutput</c>.
    /// </param>
    /// <param name="requestsStream">The positions to scroll to.</param>
    /// <returns>The bindables.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="bindableFactory" /> or <paramref name="requestsStream" /> is null.
    /// </exception>
    internal static ScrollRequestBindables CreateScrollRequest(
        this IBindableFactory bindableFactory,
        Stream<int> requestsStream) =>
        bindableFactory.CreateScrollRequest(requestsStream: requestsStream, clearsStream: Stream.Never<Unit>());

    /// <summary>
    ///     Makes the bindables that ask a list control to scroll to a position, and that receive
    ///     the report that it did. The view model can also clear the request.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the overload without <paramref name="clearsStream" />, with one addition. Each
    ///         value on <paramref name="clearsStream" /> sets the request to none. Use it to withdraw a
    ///         request that the control did not use yet.
    ///     </para>
    ///     <para>
    ///         When a request and a clear or a report come in one transaction, the request wins.
    ///     </para>
    /// </remarks>
    /// <param name="bindableFactory">
    ///     The factory that makes the values. A view model gets it from <c>IOutput</c>.
    /// </param>
    /// <param name="requestsStream">The positions to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw the request.</param>
    /// <returns>The bindables.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="bindableFactory" />, <paramref name="requestsStream" />, or
    ///     <paramref name="clearsStream" /> is null.
    /// </exception>
    internal static ScrollRequestBindables CreateScrollRequest(
        this IBindableFactory bindableFactory,
        Stream<int> requestsStream,
        Stream<Unit> clearsStream)
    {
        Argument.ThrowIfNull(argument: bindableFactory, paramName: nameof(bindableFactory));
        Argument.ThrowIfNull(argument: requestsStream, paramName: nameof(requestsStream));
        Argument.ThrowIfNull(argument: clearsStream, paramName: nameof(clearsStream));

        // One transaction, so that the bindables start from one instant as the rest of the view model does.
        return Transaction.Run(
            f: () =>
            {
                // The reports of the view. The control reports one time for each request that it handles.
                StreamSink<ScrollRequest> handledStreamSink = Stream.CreateSink<ScrollRequest>();

                // Each source is a change of the state. A request wins over a clear, and a clear over a
                // report. A report clears the request only if it is the request that is there now.
                Cell<Maybe<ScrollRequest>> requestCell =
                    requestsStream.Map(f: static position => Change(f: state => state.Ask(position: position)))
                        .OrElse(stream2: clearsStream.Map(f: static _ => Change(f: static state => state.Clear())))
                        .OrElse(
                            stream2: handledStreamSink.Map(
                                f: static reported =>
                                    Change(f: state => state.IsFor(request: reported) ? state.Clear() : state)))
                        .Accum(initialState: State.Empty, f: static (change, state) => change(arg: state))
                        .Map(f: static state => state.Request);

                return new ScrollRequestBindables(
                    request: bindableFactory.CreateOneWay(cell: requestCell),
                    handled: bindableFactory.CreateBindableAction(firingsStreamSink: handledStreamSink));
            });
    }

    /// <summary>
    ///     Makes the bindables that ask a list control to scroll to a key of a collection, and that
    ///     receive the report that it did. The view model can also clear the request.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A key on <paramref name="requestsStream" /> makes a request only if <paramref name="keysCell" />
    ///         has the key after the edits of that transaction. The request keeps the key and not a
    ///         position. Its position is the position of the key in <paramref name="keysCell" />. Thus, the
    ///         position of a request that waits follows the key when the collection changes, and an
    ///         edit does not change its number. While the collection does not have the key, the
    ///         request is none.
    ///     </para>
    ///     <para>
    ///         A report clears the request only if it has the number of the request and the
    ///         position of the key at the report. A report with the number and a different position
    ///         is from before an edit: the control scrolled to a position that the key left. The
    ///         request then stays. It keeps its number and gets the next attempt, which makes it a
    ///         value that the control did not handle. The same occurs while
    ///         <paramref name="keysCell" /> does not have the key. Thus, the request is never equal to
    ///         a value that the control reported. A report with a different number or attempt
    ///         changes nothing.
    ///     </para>
    ///     <para>
    ///         Each value on <paramref name="clearsStream" /> sets the request to none. When a request and
    ///         a clear or a report come in one transaction, the request wins.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys of the collection.</typeparam>
    /// <typeparam name="TIdentity">The type of the immutable part of an item.</typeparam>
    /// <typeparam name="TState">The type of the mutable part of an item.</typeparam>
    /// <param name="bindableFactory">
    ///     The factory that makes the values. A view model gets it from <c>IOutput</c>.
    /// </param>
    /// <param name="requestsStream">The keys to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw the request.</param>
    /// <param name="keysCell">The keys of the collection, in their sequence.</param>
    /// <returns>The bindables.</returns>
    internal static ScrollRequestBindables CreateScrollRequestByKey<TKey, TIdentity, TState>(
        this IBindableFactory bindableFactory,
        Stream<TKey> requestsStream,
        Stream<Unit> clearsStream,
        Cell<OrderedKeys<TKey, TIdentity, TState>> keysCell)
        where TKey : notnull
        where TIdentity : notnull =>
        // One transaction, as in the method by position.
        Transaction.Run(
            f: () =>
            {
                StreamSink<ScrollRequest> handledStreamSink = Stream.CreateSink<ScrollRequest>();

                // SnapshotLatest gives the keys after the edits of the transaction of the request. Snapshot
                // gives the keys from before the edits, and with those a key that the transaction adds
                // makes no request. The requests do not change the keys, thus SnapshotLatest closes no
                // loop. The filter drops a key that the collection does not have.
                Stream<TKey> askedStream =
                    requestsStream.SnapshotLatest(
                            cell: keysCell,
                            f: static (key, all) => Maybe.SomeIf(condition: all.Contains(key: key), value: key))
                        .FilterSome();

                // The changes of the state are those of the method by position, with a key for a position.
                // A report also reads the keys, because the state has no position to compare with. The
                // action sends each report in a transaction of its own, thus Snapshot gives the same keys.
                // SnapshotLatest keeps the rule of the requests above if a report and an edit come in one
                // transaction.
                Cell<KeyState<TKey>> stateCell =
                    askedStream.Map(f: static key => KeyChange<TKey>(f: state => state.Ask(key: key)))
                        .OrElse(
                            stream2: clearsStream.Map(f: static _ => KeyChange<TKey>(f: static state => state.Clear())))
                        .OrElse(
                            stream2: handledStreamSink.SnapshotLatest(
                                cell: keysCell,
                                f: static (reported, all) =>
                                    KeyChange<TKey>(f: state => state.Report(reported: reported, keys: all))))
                        .Accum(initialState: KeyState<TKey>.Empty, f: static (change, state) => change(arg: state));

                // A position is correct only for the keys of one instant, thus the state does not hold one.
                // The lift reads the key and the keys of the same instant. An edit of the collection moves
                // a request that waits, and the removal of its key makes it none. Most edits do not change
                // the request, and the calm stops those. Without it, each edit of the collection posts a
                // refresh of the request to the binding thread.
                Cell<Maybe<ScrollRequest>> requestCell =
                    stateCell.Lift(cell2: keysCell, f: static (state, all) => state.RequestIn(keys: all)).Calm();

                return new ScrollRequestBindables(
                    request: bindableFactory.CreateOneWay(cell: requestCell),
                    handled: bindableFactory.CreateBindableAction(firingsStreamSink: handledStreamSink));
            });

    // Names the type once, so that a lambda that changes the state reads as a value.
    private static Func<State, State> Change(Func<State, State> f) => f;

    private static Func<KeyState<TKey>, KeyState<TKey>> KeyChange<TKey>(Func<KeyState<TKey>, KeyState<TKey>> f)
        where TKey : notnull =>
        f;

    // The request that is there now, and the number that the next request gets. The number goes up
    // at each request and never down. Thus, no two requests of one source are equal.
    private readonly record struct State(Maybe<ScrollRequest> Request, long Next)
    {
        internal static State Empty { get; } = new(Request: Maybe<ScrollRequest>.None, Next: 0);

        internal State Ask(int position) =>
            new(
                Request: Maybe<ScrollRequest>.Some(
                    value: new ScrollRequest(Position: position, Number: this.Next, Attempt: 0)),
                Next: this.Next + 1);

        internal State Clear() => this with { Request = Maybe<ScrollRequest>.None };

        internal bool IsFor(ScrollRequest request) =>
            this.Request.Equals(other: Maybe<ScrollRequest>.Some(value: request));
    }

    // The key of a request, with the number of the request and the number of reports that the source refused.
    private readonly record struct KeyRequest<TKey>(TKey Key, long Number, int Attempt)
        where TKey : notnull;

    // The state of the method by key. It has the key of the request that is there now, where the state of
    // the method by position has the request. The numbers are the same.
    private readonly record struct KeyState<TKey>(Maybe<KeyRequest<TKey>> Asked, long Next)
        where TKey : notnull
    {
        internal static KeyState<TKey> Empty { get; } = new(Asked: Maybe<KeyRequest<TKey>>.None, Next: 0);

        internal KeyState<TKey> Ask(TKey key) =>
            new(
                Asked: Maybe<KeyRequest<TKey>>.Some(
                    value: new KeyRequest<TKey>(Key: key, Number: this.Next, Attempt: 0)),
                Next: this.Next + 1);

        internal KeyState<TKey> Clear() => this with { Asked = Maybe<KeyRequest<TKey>>.None };

        private KeyState<TKey> AskAgain(KeyRequest<TKey> asked) =>
            this with { Asked = Maybe<KeyRequest<TKey>>.Some(value: asked with { Attempt = asked.Attempt + 1 }) };

        // A report clears the request only if it is equal to the request in the keys. A report with the
        // number of the request and a different position is for a scroll to a position that the key left.
        // The request then gets the next attempt. Thus, it is never equal to a value that the control
        // reported, and the control does not see it as a value that it handled. It keeps its number, because
        // a new number is a new request, and brings the list back after the user scrolled away. A report with
        // a different number or attempt is not for this value.
        internal KeyState<TKey> Report<TIdentity, TState>(
            ScrollRequest reported,
            OrderedKeys<TKey, TIdentity, TState> keys)
            where TIdentity : notnull =>
            this.RequestIn(keys: keys).Equals(other: Maybe<ScrollRequest>.Some(value: reported))
                ? this.Clear()
                : this.Asked.Match(
                    state: (State: this, reported.Number, reported.Attempt),
                    onSome: static (current, asked) =>
                        asked.Number == current.Number && asked.Attempt == current.Attempt
                            ? current.State.AskAgain(asked: asked)
                            : current.State,
                    onNone: static current => current.State);

        internal Maybe<ScrollRequest> RequestIn<TIdentity, TState>(OrderedKeys<TKey, TIdentity, TState> keys)
            where TIdentity : notnull =>
            this.Asked.SelectMany(
                transformation: asked => keys.IndexOf(key: asked.Key),
                collation: static (asked, position) =>
                    new ScrollRequest(Position: position, Number: asked.Number, Attempt: asked.Attempt));
    }
}
