using JetBrains.Annotations;

namespace MorseCode.StagedConstruction;

/// <summary>
///     The value that a <see cref="StageContinuation{TOutput,TNext,TResult}" />
///     returns. Only <see cref="Constructor{TBaseValues}.Construct{TResult}" />
///     makes one.
/// </summary>
/// <remarks>
///     <para>
///         A continuation returns the result of <c>Construct</c>. Or, it returns
///         the result of <c>Advance</c> on the handle for the subsequent step,
///         which gives that result back without a change. The compiler checks
///         only the type of the value that a continuation returns. Thus, a
///         continuation that does not call <c>Construct</c> compiles only if it
///         returns null or the result of a different handle. The analyzer of this
///         package reports these two values. The handle is the only source of the
///         values of the base. This type is the only result.
///     </para>
///     <para>
///         The first stage of a base is its static <c>CreateBase</c> method. It
///         gets the value through the <c>Unwrap</c> method of the first handle that
///         it gave to the continuation, and gives the value to its caller.
///     </para>
/// </remarks>
/// <typeparam name="TResult">The type of the value. Usually, it is the subclass.</typeparam>
[PublicAPI]
public sealed class Constructed<TResult>
{
    // Only Construct makes an instance. The constructor is internal so that this stays true.
    internal Constructed(TResult value) => this.Value = value;

    /// <summary>
    ///     Gets the value that the constructor of the subclass returned.
    /// </summary>
    /// <remarks>
    ///     This property does not tell which handle made the value. A base uses
    ///     <see cref="Constructor{TBaseValues}.Unwrap{TResult}" /> or
    ///     <see cref="Stage{TInput,TOutput,TNext}.Unwrap{TResult}" /> to refuse the
    ///     result of a different handle.
    /// </remarks>
    public TResult Value { get; }
}
