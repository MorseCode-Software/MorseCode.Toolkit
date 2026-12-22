using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Compares two values as objects, and not by their members.
/// </summary>
/// <remarks>
///     <c>ReferenceEqualityComparer</c> does this on .NET 5 and later. These tests also
///     run on net472, which does not have it.
/// </remarks>
// ReSharper disable once InheritdocConsiderUsage - The summary of IEqualityComparer does not say how this one compares.
internal sealed class SameObjectComparer : IEqualityComparer<object?>
{
    private SameObjectComparer()
    {
    }

    /// <summary>
    ///     The one comparer.
    /// </summary>
    public static SameObjectComparer Instance { get; } = new();

    bool IEqualityComparer<object?>.Equals(object? x, object? y) => ReferenceEquals(objA: x, objB: y);

    int IEqualityComparer<object?>.GetHashCode(object? obj) => obj is null ? 0 : RuntimeHelpers.GetHashCode(o: obj);
}
