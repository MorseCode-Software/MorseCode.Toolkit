using System;

namespace MorseCode.Controls.UI;

/// <summary>
///     A part of a line, in the direction in which a list scrolls.
/// </summary>
/// <param name="Start">The place where the part starts.</param>
/// <param name="Length">The length of the part.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of ValueType does not say what an interval is.
internal readonly record struct Interval(double Start, double Length)
{
    /// <summary>
    ///     Gets the place where the part ends.
    /// </summary>
    public double End => this.Start + this.Length;

    /// <summary>
    ///     Finds the length that this part and a different part have in common.
    /// </summary>
    /// <param name="other">The different part.</param>
    /// <returns>The length. It is negative when there is a space between the two parts.</returns>
    public double SharedWith(Interval other) =>
        Math.Min(val1: this.End, val2: other.End) - Math.Max(val1: this.Start, val2: other.Start);
}
