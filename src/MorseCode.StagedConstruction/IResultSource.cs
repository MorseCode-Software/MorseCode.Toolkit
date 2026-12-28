using System.Collections.Generic;

namespace MorseCode.StagedConstruction;

/// <summary>
///     A handle that can tell if it is the source of a result. The type of the values of a handle, and of the
///     output of a stage, is not known where a different handle asks. Thus, the two handles have this interface.
/// </summary>
internal interface IResultSource
{
    /// <summary>
    ///     Gives true if this handle can tell by itself that <paramref name="result" /> is its
    ///     own. If it cannot, it adds the handles that can.
    /// </summary>
    /// <param name="result">The result to examine.</param>
    /// <param name="others">
    ///     The handles that <see cref="ResultSource" /> asks next. This handle does not ask them,
    ///     because two handles of a base can know each other, and a call from one to the other
    ///     would then not end.
    /// </param>
    /// <returns>True for a result of this handle.</returns>
    bool Examine(ResultIdentity result, Stack<IResultSource> others);
}
