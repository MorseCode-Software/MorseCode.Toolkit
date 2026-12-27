using System;

namespace MorseCode.StagedConstruction;

/// <summary>
///     Gets the value from a result, for each type of handle.
/// </summary>
internal static class ResultSource
{
    // A null result is an error of the continuation, and not of the base that calls Unwrap. Thus, it is not an
    // ArgumentNullException. The comparison is of the result itself and not of its value, because a struct has no
    // instance to compare.
    public static TResult Unwrap<TResult>(IResultSource handle, Constructed<TResult>? result) =>
        result is not null && handle.IsSourceOf(result: result)
            ? result.Value
            : throw new InvalidOperationException(
                message: $"The continuation returned {(result is null ? "null" : "a result of a different handle")}. "
                         + "It must return the result of Construct on the handle that the base gave to it.");
}
