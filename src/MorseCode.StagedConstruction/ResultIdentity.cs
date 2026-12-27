namespace MorseCode.StagedConstruction;

/// <summary>
///     What tells one result from a different one: the <see cref="Constructed{TResult}" /> itself, and the
///     instance in it.
/// </summary>
internal readonly struct ResultIdentity
{
    private readonly object? constructed;

    // The value of the result, or null for a struct, which has no instance.
    private readonly object? instance;

    private ResultIdentity(object constructed, object? instance)
    {
        this.constructed = constructed;
        this.instance = instance;
    }

    /// <summary>
    ///     Makes the identity of <paramref name="result" />.
    /// </summary>
    /// <param name="result">
    ///     The result. A continuation can return null with the ! operator, and the identity of null is
    ///     the same as no other.
    /// </param>
    /// <typeparam name="TResult">The type of the value.</typeparam>
    /// <returns>The identity.</returns>
    public static ResultIdentity Of<TResult>(Constructed<TResult>? result) =>
        result is null
            ? default
            : new ResultIdentity(constructed: result, instance: typeof(TResult).IsValueType ? null : result.Value);

    /// <summary>
    ///     Gives true if the two are one result, or if they hold one instance.
    /// </summary>
    /// <remarks>
    ///     A base between two others can wrap the handle that it got. Each handle then makes a result of
    ///     its own, and the two results hold one instance.
    /// </remarks>
    /// <param name="other">The other identity.</param>
    /// <returns>True for one result.</returns>
    public bool IsSameAs(ResultIdentity other) =>
        (this.constructed is not null && ReferenceEquals(objA: this.constructed, objB: other.constructed))
        || (this.instance is not null && ReferenceEquals(objA: this.instance, objB: other.instance));
}
