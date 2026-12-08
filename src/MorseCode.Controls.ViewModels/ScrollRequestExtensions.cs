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
    ///         The request is none at first. Each position on <paramref name="requests" /> makes it
    ///         a request for that position, with the next number. The control reports the request
    ///         that it handled, and that clears the request only if the request is still that one.
    ///         Thus, a request that the view model makes before the view binds is still there when
    ///         the view binds. A newer request that comes while a report is on its way is not
    ///         cleared, also when it asks for the same position. Use a bindable action to fire
    ///         <paramref name="requests" />.
    ///     </para>
    /// </remarks>
    /// <param name="bindableFactory">The factory that makes the values. A view model gets it from <c>IOutput</c>.</param>
    /// <param name="requests">The positions to scroll to.</param>
    /// <returns>The bindables.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="bindableFactory" /> or <paramref name="requests" /> is null.
    /// </exception>
    internal static ScrollRequestBindables CreateScrollRequest(
        this IBindableFactory bindableFactory,
        Stream<int> requests) =>
        bindableFactory.CreateScrollRequest(requests: requests, clears: Stream.Never<Unit>());

    /// <summary>
    ///     Makes the bindables that ask a list control to scroll to a position, and that receive
    ///     the report that it did. The view model can also clear the request.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the overload without <paramref name="clears" />, with one addition. Each
    ///         value on <paramref name="clears" /> sets the request to none. Use it to withdraw a
    ///         request that the control did not use yet.
    ///     </para>
    ///     <para>
    ///         When a request and a clear or a report come in one transaction, the request wins.
    ///     </para>
    /// </remarks>
    /// <param name="bindableFactory">The factory that makes the values. A view model gets it from <c>IOutput</c>.</param>
    /// <param name="requests">The positions to scroll to.</param>
    /// <param name="clears">The events that withdraw the request.</param>
    /// <returns>The bindables.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="bindableFactory" />, <paramref name="requests" />, or
    ///     <paramref name="clears" /> is null.
    /// </exception>
    internal static ScrollRequestBindables CreateScrollRequest(
        this IBindableFactory bindableFactory,
        Stream<int> requests,
        Stream<Unit> clears)
    {
        Argument.ThrowIfNull(argument: bindableFactory, paramName: nameof(bindableFactory));
        Argument.ThrowIfNull(argument: requests, paramName: nameof(requests));
        Argument.ThrowIfNull(argument: clears, paramName: nameof(clears));

        // One transaction, so that the bindables start from one instant as the rest of the view model does.
        return Transaction.Run(
            f: () =>
            {
                // The reports of the view. The control reports one time for each request that it handles.
                StreamSink<ScrollRequest> handled = Stream.CreateSink<ScrollRequest>();

                // Each source is a change of the state. A request wins over a clear, and a clear over a
                // report. A report clears the request only if it is the request that is there now.
                Cell<Maybe<ScrollRequest>> request =
                    requests.Map(f: static position => Change(f: state => state.Ask(position: position)))
                        .OrElse(stream2: clears.Map(f: static _ => Change(f: static state => state.Clear())))
                        .OrElse(
                            stream2: handled.Map(
                                f: static reported =>
                                    Change(f: state => state.IsFor(request: reported) ? state.Clear() : state)))
                        .Accum(initialState: State.Empty, f: static (change, state) => change(arg: state))
                        .Map(f: static state => state.Request);

                return new ScrollRequestBindables(
                    request: bindableFactory.CreateOneWay(cell: request),
                    handled: bindableFactory.CreateBindableAction(firingsStreamSink: handled));
            });
    }

    /// <summary>
    ///     Makes the bindables that ask a list control to scroll to a key of a collection, and that
    ///     receive the report that it did. The view model can also clear the request.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A key on <paramref name="requests" /> makes a request only if <paramref name="keys" />
    ///         has the key after the edits of that transaction. The request keeps the key and its
    ///         number. Its position is the position of the key in <paramref name="keys" />. Thus, the
    ///         position of a request that waits follows the key when the collection changes. While
    ///         the collection does not have the key, the request is none.
    ///     </para>
    ///     <para>
    ///         A report of the control clears the request that has the number of the report. The
    ///         position of the report can be from before an edit. Each value on
    ///         <paramref name="clears" /> sets the request to none. When a request and a clear or a
    ///         report come in one transaction, the request wins.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys of the collection.</typeparam>
    /// <typeparam name="TIdentity">The type of the immutable part of an item.</typeparam>
    /// <typeparam name="TState">The type of the mutable part of an item.</typeparam>
    /// <param name="bindableFactory">The factory that makes the values. A view model gets it from <c>IOutput</c>.</param>
    /// <param name="requests">The keys to scroll to.</param>
    /// <param name="clears">The events that withdraw the request.</param>
    /// <param name="keys">The keys of the collection, in their sequence.</param>
    /// <returns>The bindables.</returns>
    internal static ScrollRequestBindables CreateScrollRequestByKey<TKey, TIdentity, TState>(
        this IBindableFactory bindableFactory,
        Stream<TKey> requests,
        Stream<Unit> clears,
        Cell<OrderedKeys<TKey, TIdentity, TState>> keys)
        where TKey : notnull
        where TIdentity : notnull =>
        // One transaction, as in the method by position.
        Transaction.Run(
            f: () =>
            {
                StreamSink<ScrollRequest> handled = Stream.CreateSink<ScrollRequest>();

                // SnapshotLatest gives the keys after the edits of the transaction of the request. Snapshot
                // gives the keys from before the edits, and with those a key that the transaction adds
                // makes no request. The requests do not change the keys, thus SnapshotLatest closes no
                // loop. The filter drops a key that the collection does not have.
                Stream<TKey> asked =
                    requests.SnapshotLatest(
                            cell: keys,
                            f: static (key, all) => Maybe.SomeIf(condition: all.Contains(key: key), value: key))
                        .FilterSome();

                // The changes of the state are those of the method by position, with a key for a position.
                Cell<KeyState<TKey>> state =
                    asked.Map(f: static key => KeyChange<TKey>(f: state => state.Ask(key: key)))
                        .OrElse(stream2: clears.Map(f: static _ => KeyChange<TKey>(f: static state => state.Clear())))
                        .OrElse(
                            stream2: handled.Map(
                                f: static reported =>
                                    KeyChange<TKey>(
                                        f: state => state.IsFor(request: reported) ? state.Clear() : state)))
                        .Accum(initialState: KeyState<TKey>.Empty, f: static (change, state) => change(arg: state));

                // A position is correct only for the keys of one instant, thus the state does not hold one.
                // The lift reads the key and the keys of the same instant. An edit of the collection moves
                // a request that waits, and the removal of its key makes it none. Most edits do not change
                // the request, and the calm stops those. Without it, each edit of the collection posts a
                // refresh of the request to the binding thread.
                Cell<Maybe<ScrollRequest>> request =
                    state.Lift(cell2: keys, f: static (state, all) => state.RequestIn(keys: all)).Calm();

                return new ScrollRequestBindables(
                    request: bindableFactory.CreateOneWay(cell: request),
                    handled: bindableFactory.CreateBindableAction(firingsStreamSink: handled));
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
                Request: Maybe<ScrollRequest>.Some(value: new ScrollRequest(Position: position, Number: this.Next)),
                Next: this.Next + 1);

        internal State Clear() => this with { Request = Maybe<ScrollRequest>.None };

        internal bool IsFor(ScrollRequest request) =>
            this.Request.Equals(other: Maybe<ScrollRequest>.Some(value: request));
    }

    // The key of a request, with the number of the request.
    private readonly record struct KeyRequest<TKey>(TKey Key, long Number)
        where TKey : notnull;

    // The state of the method by key. It has the key of the request that is there now, where the state of
    // the method by position has the request. The numbers are the same.
    private readonly record struct KeyState<TKey>(Maybe<KeyRequest<TKey>> Asked, long Next)
        where TKey : notnull
    {
        internal static KeyState<TKey> Empty { get; } = new(Asked: Maybe<KeyRequest<TKey>>.None, Next: 0);

        internal KeyState<TKey> Ask(TKey key) =>
            new(
                Asked: Maybe<KeyRequest<TKey>>.Some(value: new KeyRequest<TKey>(Key: key, Number: this.Next)),
                Next: this.Next + 1);

        internal KeyState<TKey> Clear() => this with { Asked = Maybe<KeyRequest<TKey>>.None };

        // Only the number. The position of the request changes while the request waits, thus a report can
        // have the position from before an edit. No two requests have the same number.
        internal bool IsFor(ScrollRequest request) =>
            this.Asked.Match(
                state: request.Number,
                onSome: static (number, asked) => asked.Number == number,
                onNone: static _ => false);

        internal Maybe<ScrollRequest> RequestIn<TIdentity, TState>(OrderedKeys<TKey, TIdentity, TState> keys)
            where TIdentity : notnull =>
            this.Asked.SelectMany(
                transformation: asked => keys.IndexOf(key: asked.Key),
                collation: static (asked, position) => new ScrollRequest(Position: position, Number: asked.Number));
    }
}
