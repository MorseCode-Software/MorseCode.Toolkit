using JetBrains.Annotations;

namespace MorseCode.Controls.ViewModels;

// The number is necessary. With the position only, a second request for a position equals the first. Then, the
// control scrolls only if it saw none between the two. A binding thread that takes two changes together shows it
// only the last.
//
// The number stays when a source refuses a report. The control does not scroll again for the number of a request
// that the user left. The attempt makes the value different from the value that the control reported. It has no
// default, because a source that forgets it gives the reported value again, and the control does nothing.
/// <summary>
///     A request of a view model to show a position, with the number of the request.
/// </summary>
/// <remarks>
///     A source gives each request the next number. Thus, two requests of one source are never
///     equal, also when they ask for the same position. The control scrolls for each value
///     until the row of the position is on the screen, and reports the value one time. A
///     scroll of the user ends the wait, and the control does not report the value then. A later value
///     with the same number does not start it again. A source by key gives such a value when the
///     key moves, or when the source refuses a report.
/// </remarks>
/// <param name="Position">The position to show.</param>
/// <param name="Number">The number of the request in its source. The first request has the number 0.</param>
/// <param name="Attempt">
///     How many times the source refused a report of the request. A new request has the
///     attempt 0. A source by key refuses a report with a position that the key left. The
///     request then stays, with the same number and the next attempt. It is a different value,
///     and a control scrolls for it and reports it, unless the user scrolled away from the
///     request.
/// </param>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of ValueType does not say what a request is.
public readonly record struct ScrollRequest(int Position, long Number, int Attempt);
