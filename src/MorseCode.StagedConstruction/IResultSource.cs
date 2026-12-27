namespace MorseCode.StagedConstruction;

/// <summary>
///     A handle that can tell if it is the source of a result. The type of the values of a handle, and of the
///     output of a stage, is not known where a different handle asks. Thus, the two handles have this interface.
/// </summary>
internal interface IResultSource
{
    /// <summary>
    ///     Gives true if this handle, or a handle that it gave to the caller, made
    ///     <paramref name="result" />.
    /// </summary>
    /// <param name="result">The <see cref="Constructed{TResult}" />, and not its value.</param>
    /// <returns>True for a result of this handle.</returns>
    bool IsSourceOf(object result);
}
