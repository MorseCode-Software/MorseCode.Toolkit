using System;
using Avalonia.Threading;
using JetBrains.Annotations;
using MorseCode.Controls.ViewModels;
using SodaFlow;

namespace MorseCode.Controls.UI.Avalonia;

/// <summary>
///     Listens to a stream or a cell of SodaFlow, and runs the handler on the
///     thread of a dispatcher.
/// </summary>
/// <remarks>
///     <para>
///         Use these methods in code that has no binding scheduler, such as a
///         control or the code of a view. The caller gets the dispatcher on the
///         thread of the user interface and gives it to the method.
///     </para>
///     <para>
///         The handler runs after the transaction, in the sequence of the
///         transactions. Thus, it can use a control, and it can send to a sink. The
///         code that sends does not wait for the handler.
///     </para>
///     <para>
///         The handler runs before the next layout. Thus, the size and the position
///         of a control are those from before the change. To get the new ones, call
///         <see cref="global::Avalonia.Layout.Layoutable.UpdateLayout" /> first.
///     </para>
/// </remarks>
[PublicAPI]
public static class RunOnDispatcherExtensions
{
    /// <summary>
    ///     Listens to a stream, and gives each value to the handler on the thread
    ///     of the dispatcher.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="stream">The stream.</param>
    /// <param name="dispatcher">The dispatcher that runs the handler.</param>
    /// <param name="handler">The handler to run with each value.</param>
    /// <returns>
    ///     The listener. Keep it for as long as the handler must run. A call to its
    ///     <see cref="IDisposable.Dispose" /> stops the listener.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         After <see cref="IDisposable.Dispose" /> returns on the thread of the
    ///         dispatcher, the handler does not run again. A value that waits in the
    ///         dispatcher at that time does not get to the handler.
    ///     </para>
    ///     <para>
    ///         A throw from the handler comes out of the dispatcher. The
    ///         <see cref="Dispatcher" /> of Avalonia raises
    ///         <see cref="Dispatcher.UnhandledException" />.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="stream" />, <paramref name="dispatcher" />, or
    ///     <paramref name="handler" /> is null.
    /// </exception>
    public static IListener RunOnDispatcher<T>(
        this Stream<T> stream,
        IDispatcher dispatcher,
        Action<T> handler)
    {
        Argument.ThrowIfNull(argument: dispatcher, paramName: nameof(dispatcher));

        return stream.ListenOn(post: action => Post(dispatcher: dispatcher, action: action), handler: handler);
    }

    /// <summary>
    ///     Listens to a cell, and gives the current value and each update to the
    ///     handler on the thread of the dispatcher.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="cell">The cell.</param>
    /// <param name="dispatcher">The dispatcher that runs the handler.</param>
    /// <param name="handler">The handler to run with each value.</param>
    /// <returns>
    ///     The listener. Keep it for as long as the handler must run. A call to its
    ///     <see cref="IDisposable.Dispose" /> stops the listener.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The current value also goes through the dispatcher. Thus, the handler
    ///         does not run before this method returns, also when the caller is on
    ///         the thread of the dispatcher.
    ///     </para>
    ///     <para>
    ///         After <see cref="IDisposable.Dispose" /> returns on the thread of the
    ///         dispatcher, the handler does not run again. A value that waits in the
    ///         dispatcher at that time does not get to the handler.
    ///     </para>
    ///     <para>
    ///         A throw from the handler comes out of the dispatcher. The
    ///         <see cref="Dispatcher" /> of Avalonia raises
    ///         <see cref="Dispatcher.UnhandledException" />.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="cell" />, <paramref name="dispatcher" />, or
    ///     <paramref name="handler" /> is null.
    /// </exception>
    public static IListener RunOnDispatcher<T>(this Cell<T> cell, IDispatcher dispatcher, Action<T> handler)
    {
        Argument.ThrowIfNull(argument: dispatcher, paramName: nameof(dispatcher));

        return cell.ListenOn(post: action => Post(dispatcher: dispatcher, action: action), handler: handler);
    }

    // One priority for all of the values. A dispatcher keeps the sequence only between posts of one priority. The
    // binding schedulers of SodaFlow give the values of a transaction to the view with Normal. Thus, the handler has
    // the same priority. Default is lower than Normal and lower than Render, which runs the layout.
    private static void Post(IDispatcher dispatcher, Action action) =>
        dispatcher.Post(action: action, priority: DispatcherPriority.Normal);
}
