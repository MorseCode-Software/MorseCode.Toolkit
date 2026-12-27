using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MorseCode.StagedConstruction;

/// <summary>
///     Gets the value from a result, for each type of handle.
/// </summary>
internal static class ResultSource
{
    // A null result is an error of the continuation, and not of the base that calls Unwrap. Thus, it is not an
    // ArgumentNullException.
    public static TResult Unwrap<TResult>(IResultSource handle, Constructed<TResult>? result) =>
        result is not null && IsSource(handle: handle, result: ResultIdentity.Of(result: result))
            ? result.Value
            : throw new InvalidOperationException(
                message: $"The continuation returned {(result is null ? "null" : "a result of a different handle")}. "
                         + "It must return the result of Construct or Advance on the handle that the base gave to it.");

    // Asks each handle one time. A base can make handles that know each other, or a handle that knows itself.
    private static bool IsSource(IResultSource handle, ResultIdentity result)
    {
        HashSet<IResultSource> asked = new(comparer: ByReference.Instance);
        Stack<IResultSource> others = new();
        others.Push(item: handle);

        while (others.Count > 0)
        {
            IResultSource next = others.Pop();

            if (asked.Add(item: next) && next.Examine(result: result, others: others))
            {
                return true;
            }
        }

        return false;
    }

    // A handle of a base can have an Equals of its own.
    private sealed class ByReference : IEqualityComparer<IResultSource>
    {
        public static readonly ByReference Instance = new();

        public bool Equals(IResultSource? x, IResultSource? y) => ReferenceEquals(objA: x, objB: y);

        public int GetHashCode(IResultSource obj) => RuntimeHelpers.GetHashCode(o: obj);
    }
}
