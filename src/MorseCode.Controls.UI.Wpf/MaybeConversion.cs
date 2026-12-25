using System.Diagnostics;
using System.Windows;

namespace MorseCode.Controls.UI.Wpf;

/// <summary>
///     The errors that the two Maybe converters give.
/// </summary>
internal static class MaybeConversion
{
    // WPF gives an identifier to each of its own messages. Zero is not one of them.
    private const int TraceId = 0;

    /// <summary>
    ///     Writes an error to the data binding trace of WPF, and gives the value that tells a binding that
    ///     the conversion failed. The binding then does not write.
    /// </summary>
    /// <param name="message">The message of the error.</param>
    /// <returns><see cref="DependencyProperty.UnsetValue" />.</returns>
    // The result cannot hold a message, thus the message goes to the trace. An exception is not an alternative: WPF
    // does not catch it, and it goes to the code that set the property of the control.
    public static object Fail(string message)
    {
        PresentationTraceSources.DataBindingSource.TraceEvent(
            eventType: TraceEventType.Error,
            id: TraceId,
            message: message);

        return DependencyProperty.UnsetValue;
    }

    /// <summary>
    ///     Describes a value for the message of an error.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>"null", or the type of the value.</returns>
    public static string Describe(object? value) => value == null ? "null" : $"a {value.GetType()}";
}
