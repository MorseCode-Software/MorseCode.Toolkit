using System;
using JetBrains.Annotations;

namespace MorseCode.StagedConstruction;

/// <summary>
///     The handle for the step after the last stage of a base. It gives the values
///     of the base to the constructor of the subclass.
/// </summary>
/// <remarks>
///     <para>
///         The subclass must use a handle one time only: it calls
///         <see cref="Construct{TResult}" /> or
///         <see cref="Select{TSelectedValues}" />, one time. A second call to
///         either fails, also when two threads call at the same time.
///     </para>
///     <para>
///         A base that needs a handle of its own derives from this class and
///         implements <see cref="ConstructCore{TResult}" />. It can also override
///         <see cref="SelectCore{TSelectedValues}" />.
///         <see cref="Construct{TResult}" /> and
///         <see cref="Select{TSelectedValues}" /> refuse a second call. Thus, the
///         two methods do not check for one.
///     </para>
///     <para>
///         A base can keep the constructor of <typeparamref name="TBaseValues" />
///         private. Then, this handle is the only source of the values. Thus, the
///         subclass cannot call its own constructor before the base completes all
///         of its stages.
///     </para>
///     <para>
///         <see cref="Construct{TResult}" /> returns a
///         <see cref="Constructed{TResult}" />, and only a <c>Construct</c>
///         method makes one. The continuation of the subclass must return one.
///         The compiler checks only that type, and not that the value came from
///         this handle. The analyzer of this package reports a continuation that
///         returns null or the result of a different handle. A base that gets the
///         value through <see cref="Unwrap{TResult}" /> also refuses them when it
///         runs.
///     </para>
/// </remarks>
/// <typeparam name="TBaseValues">
///     The type of the values of the base. The subclass keeps them for delegation,
///     or it gives them to the constructor of its base class.
/// </typeparam>
[PublicAPI]
public abstract class Constructor<TBaseValues>
{
    private string? usedBy;

    // The result that Construct made. It has no value until the constructor returns.
    private object? constructed;

    // Tells if the handle that Select made is the source of a result. The type of the values of that handle is not
    // known here, thus this field holds its method and not the handle.
    private Func<object, bool>? isFromSelected;

    /// <summary>
    ///     Calls <paramref name="constructor" /> with the values of the base.
    /// </summary>
    /// <remarks>
    ///     When <paramref name="constructor" /> throws, start again with a new handle.
    /// </remarks>
    /// <param name="constructor">
    ///     The constructor of the subclass, or a function that
    ///     calls it.
    /// </param>
    /// <typeparam name="TResult">
    ///     The type that <paramref name="constructor" /> returns. The compiler gets it
    ///     from the lambda, thus the caller does not write it.
    /// </typeparam>
    /// <returns>
    ///     The value that <paramref name="constructor" /> returns, in a
    ///     <see cref="Constructed{TResult}" />.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="constructor" /> is
    ///     null.
    /// </exception>
    /// <exception cref="InvalidOperationException">A caller used this handle before.</exception>
    public Constructed<TResult> Construct<TResult>([InstantHandle] Func<TBaseValues, TResult> constructor)
    {
        // The null check occurs before the claim. Thus, a null constructor does not use the handle.
#pragma warning disable CA1510 // ArgumentNullException.ThrowIfNull does not exist on netstandard2.0 and net472.
        if (constructor is null)
        {
            throw new ArgumentNullException(paramName: nameof(constructor));
        }
#pragma warning restore CA1510

        SingleUse.Claim(usedBy: ref this.usedBy, member: nameof(this.Construct));

        Constructed<TResult> result = new(value: this.ConstructCore(constructor: constructor));
        this.constructed = result;

        return result;
    }

    /// <summary>
    ///     Gets the value from <paramref name="result" />, if this handle made it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A base calls this method on the handle that it gave to the
    ///         continuation, with the result that the continuation returned. The
    ///         <see cref="Constructed{TResult}.Value" /> property gives the value of
    ///         the result of each handle.
    ///     </para>
    ///     <para>
    ///         A result of the handle that <see cref="Select{TSelectedValues}" /> made
    ///         from this handle is also a result of this handle.
    ///     </para>
    ///     <para>
    ///         This method does not use the handle. A call before or after
    ///         <see cref="Construct{TResult}" /> does not make a different call fail.
    ///     </para>
    /// </remarks>
    /// <param name="result">The result that the continuation returned.</param>
    /// <typeparam name="TResult">The type of the value. Usually, it is the subclass.</typeparam>
    /// <returns>The value that the constructor returned.</returns>
    /// <exception cref="InvalidOperationException">
    ///     <paramref name="result" /> is null, or a different handle made it.
    /// </exception>
    public TResult Unwrap<TResult>(Constructed<TResult>? result) =>
        // A null result is an error of the continuation, and not of the base that calls this method. Thus, it is not an
        // ArgumentNullException.
        result is not null && this.IsSourceOf(result: result)
            ? result.Value
            : throw new InvalidOperationException(
                message: $"The continuation returned {(result is null ? "null" : "a result of a different handle")}. "
                         + "It must return the result of Construct on the handle that the base gave to it.");

    // Compares the result itself and not its value, because a struct has no instance to compare.
    private bool IsSourceOf(object result) =>
        ReferenceEquals(objA: this.constructed, objB: result)
        || (this.isFromSelected is { } isFrom && isFrom(arg: result));

    /// <summary>
    ///     Makes the values of the base and calls <paramref name="constructor" /> with
    ///     them.
    /// </summary>
    /// <remarks>
    ///     <see cref="Construct{TResult}" /> calls this method one time only, with a
    ///     <paramref name="constructor" /> that is not null. An override must call
    ///     <paramref name="constructor" /> before it returns, and must not keep it.
    /// </remarks>
    /// <param name="constructor">
    ///     The constructor of the subclass, or a function that
    ///     calls it.
    /// </param>
    /// <typeparam name="TResult">
    ///     The type that <paramref name="constructor" />
    ///     returns.
    /// </typeparam>
    /// <returns>The value that <paramref name="constructor" /> returns.</returns>
    protected abstract TResult ConstructCore<TResult>([InstantHandle] Func<TBaseValues, TResult> constructor);

    /// <summary>
    ///     Makes a handle that gives the result of <paramref name="selector" /> to the
    ///     constructor, and not the values of this handle.
    /// </summary>
    /// <remarks>
    ///     A base that has a base of its own uses this to add its values to the values
    ///     of that base.
    ///     After a call to this method, a call to
    ///     <see cref="Construct{TResult}" /> or to this method on this handle fails,
    ///     and only the new handle can give the values to a constructor.
    /// </remarks>
    /// <param name="selector">
    ///     The function that makes the new values from the values
    ///     of this handle.
    /// </param>
    /// <typeparam name="TSelectedValues">The type of the new values.</typeparam>
    /// <returns>The new handle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selector" /> is null.</exception>
    /// <exception cref="InvalidOperationException">A caller used this handle before.</exception>
    public Constructor<TSelectedValues> Select<TSelectedValues>(Func<TBaseValues, TSelectedValues> selector)
    {
        // The null check occurs here, where the caller is on the stack, and before the claim. Thus, a null
        // selector does not use the handle.
#pragma warning disable CA1510 // ArgumentNullException.ThrowIfNull does not exist on netstandard2.0 and net472.
        if (selector is null)
        {
            throw new ArgumentNullException(paramName: nameof(selector));
        }
#pragma warning restore CA1510

        SingleUse.Claim(usedBy: ref this.usedBy, member: nameof(this.Select));

        Constructor<TSelectedValues> selected = this.SelectCore(selector: selector);
        this.isFromSelected = selected.IsSourceOf;

        return selected;
    }

    /// <summary>
    ///     Makes the handle that <see cref="Select{TSelectedValues}" /> returns.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <see cref="Select{TSelectedValues}" /> calls this method one time only,
    ///         with a <paramref name="selector" /> that is not null. That call uses
    ///         this handle. Thus, an override cannot call
    ///         <see cref="Construct{TResult}" /> on this handle. It gets the values
    ///         from <see cref="ConstructCore{TResult}" />, or from its own fields.
    ///     </para>
    ///     <para>
    ///         The default handle calls <paramref name="selector" /> when the subclass
    ///         calls <see cref="Construct{TResult}" /> on it, and not before. Then, it
    ///         calls <see cref="ConstructCore{TResult}" /> on this handle.
    ///     </para>
    /// </remarks>
    /// <param name="selector">
    ///     The function that makes the new values from the values
    ///     of this handle.
    /// </param>
    /// <typeparam name="TSelectedValues">The type of the new values.</typeparam>
    /// <returns>The new handle.</returns>
    protected virtual Constructor<TSelectedValues> SelectCore<TSelectedValues>(
        Func<TBaseValues, TSelectedValues> selector) =>
        new SelectedConstruct<TBaseValues, TSelectedValues>(source: this, selector: selector);

    // The handle that the default SelectCore makes calls this. Select claimed this handle, so Construct
    // refuses it, and the protected ConstructCore cannot be called through a handle of a different
    // values type.
    internal TResult ConstructAfterSelect<TResult>([InstantHandle] Func<TBaseValues, TResult> constructor) =>
        this.ConstructCore(constructor: constructor);
}
