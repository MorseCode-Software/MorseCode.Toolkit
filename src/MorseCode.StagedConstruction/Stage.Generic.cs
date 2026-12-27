using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using JetBrains.Annotations;

namespace MorseCode.StagedConstruction;

/// <summary>
///     The handle for a stage of a base after its first stage. The subclass gives
///     input to the stage, and the stage gives its output and the handle for the
///     subsequent step back to the subclass.
/// </summary>
/// <remarks>
///     <para>
///         The first stage of a base is its static <c>CreateBase</c> method. Each
///         subsequent stage is a handle of this type. The handle for the step
///         after the last stage is a <see cref="Constructor{TBaseValues}" />.
///         Thus, the type of the first
///         <see cref="StageContinuation{TOutput,TNext,TResult}" /> shows all of
///         the stages in their sequence.
///     </para>
///     <para>
///         The subclass must call <see cref="Advance{TResult}" /> one time only. A
///         second call fails, also when two threads call at the same time.
///     </para>
///     <para>
///         A base that needs a stage of its own derives from this class and
///         implements <see cref="AdvanceCore{TResult}" />.
///         <see cref="Advance{TResult}" /> refuses a second call. Thus,
///         <see cref="AdvanceCore{TResult}" /> does not check for one.
///     </para>
/// </remarks>
/// <typeparam name="TInput">
///     The type of the values that the subclass gives to the
///     stage.
/// </typeparam>
/// <typeparam name="TOutput">
///     The type of the values that the stage makes for the
///     subclass.
/// </typeparam>
/// <typeparam name="TNext">
///     The type of the handle for the subsequent step: a different
///     <see cref="Stage{TInput,TOutput,TNext}" />, or a
///     <see cref="Constructor{TBaseValues}" /> after the last stage.
/// </typeparam>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The interface is internal, and its summary is not for a consumer.
public abstract class Stage<TInput, TOutput, TNext> : IResultSource
{
    private string? usedBy;

    // The result that Advance gave back. It has no value until Advance returns.
    private ResultIdentity constructed;

    // The handle that each call of the continuation got, or null when that is not a handle of this package. A derived
    // class can call the continuation more than one time, also on different threads, and return the result of one call.
    private readonly ConcurrentQueue<IResultSource?> nextHandles = new();

    /// <summary>
    ///     Does the work of the stage with <paramref name="input" />. Then, calls
    ///     <paramref name="continuation" /> with the output of the stage and with the
    ///     handle for the subsequent step.
    /// </summary>
    /// <remarks>
    ///     When the stage or <paramref name="continuation" /> throws, start again with
    ///     a new stage.
    /// </remarks>
    /// <param name="input">The values that the subclass gives to the stage.</param>
    /// <param name="continuation">
    ///     The callback that receives the output and the
    ///     handle.
    /// </param>
    /// <typeparam name="TResult">
    ///     The type of the value in the <see cref="Constructed{TResult}" /> that
    ///     <paramref name="continuation" /> returns. The compiler gets it from the
    ///     lambda, thus the caller does not write it.
    /// </typeparam>
    /// <returns>The value that <paramref name="continuation" /> returns.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="continuation" /> is
    ///     null.
    /// </exception>
    /// <exception cref="InvalidOperationException">A caller used this stage before.</exception>
    public Constructed<TResult> Advance<TResult>(
        TInput input,
        [InstantHandle] StageContinuation<TOutput, TNext, TResult> continuation)
    {
        // The null check occurs before the claim. Thus, a null continuation does not use the stage. The input
        // is not checked: its type is the choice of the base, and null can be a valid input.
#pragma warning disable CA1510 // ArgumentNullException.ThrowIfNull does not exist on netstandard2.0 and net472.
        if (continuation is null)
        {
            throw new ArgumentNullException(paramName: nameof(continuation));
        }
#pragma warning restore CA1510

        SingleUse.Claim(usedBy: ref this.usedBy, member: nameof(this.Advance));

        // The stage keeps the handles for the subsequent step, also when a derived class makes them.
        Constructed<TResult> result =
            this.AdvanceCore(
                input: input,
                continuation: (output, next) =>
                {
                    this.nextHandles.Enqueue(item: next as IResultSource);

                    return continuation(output: output, next: next);
                });

        this.constructed = ResultIdentity.Of(result: result);

        return result;
    }

    /// <summary>
    ///     Gets the value from <paramref name="result" />, if the steps from this
    ///     stage on made it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A base whose first handle is a stage calls this method on that stage,
    ///         with the result that the continuation returned. The
    ///         <see cref="Constructed{TResult}.Value" /> property gives the value of
    ///         the result of each handle.
    ///     </para>
    ///     <para>
    ///         The stage accepts a result that <see cref="Advance{TResult}" /> gave
    ///         back, if the handle for the subsequent step accepts it too. Thus, a
    ///         result of a different handle in a later step also fails. When the
    ///         value for the subsequent step is not a handle, the stage cannot ask it,
    ///         and accepts each result that <see cref="Advance{TResult}" /> gave back.
    ///     </para>
    ///     <para>
    ///         This method does not use the stage. A call before or after
    ///         <see cref="Advance{TResult}" /> does not make a different call fail.
    ///     </para>
    /// </remarks>
    /// <param name="result">The result that the continuation returned.</param>
    /// <typeparam name="TResult">The type of the value. Usually, it is the subclass.</typeparam>
    /// <returns>The value that the constructor returned.</returns>
    /// <exception cref="InvalidOperationException">
    ///     <paramref name="result" /> is null, or a different handle made it.
    /// </exception>
    public TResult Unwrap<TResult>(Constructed<TResult>? result) => ResultSource.Unwrap(handle: this, result: result);

    /// <inheritdoc />
    bool IResultSource.Examine(ResultIdentity result, Stack<IResultSource> others)
    {
        if (!this.constructed.IsSameAs(other: result))
        {
            return false;
        }

        foreach (IResultSource? handle in this.nextHandles)
        {
            if (handle is null)
            {
                return true;
            }

            others.Push(item: handle);
        }

        return false;
    }

    /// <summary>
    ///     Does the work of the stage with <paramref name="input" />. Then, calls
    ///     <paramref name="continuation" /> with the output of the stage and with the
    ///     handle for the subsequent step.
    /// </summary>
    /// <remarks>
    ///     <see cref="Advance{TResult}" /> calls this method one time only, with a
    ///     <paramref name="continuation" /> that is not null. An override must call
    ///     <paramref name="continuation" /> before it returns, and must not keep it.
    /// </remarks>
    /// <param name="input">The values that the subclass gives to the stage.</param>
    /// <param name="continuation">
    ///     The callback that receives the output and the
    ///     handle.
    /// </param>
    /// <typeparam name="TResult">
    ///     The type of the value in the <see cref="Constructed{TResult}" /> that
    ///     <paramref name="continuation" /> returns.
    /// </typeparam>
    /// <returns>The value that <paramref name="continuation" /> returns.</returns>
    protected abstract Constructed<TResult> AdvanceCore<TResult>(
        TInput input,
        [InstantHandle] StageContinuation<TOutput, TNext, TResult> continuation);
}
