namespace MorseCode.Controls.UI;

/// <summary>
///     The item of one position of a <see cref="VirtualItemList" /> before and after
///     an update.
/// </summary>
/// <param name="Index">The position.</param>
/// <param name="Before">The item before the update.</param>
/// <param name="After">The item after the update.</param>
// The properties have no init accessor. On .NET Framework and .NET Standard, one needs an IsExternalInit in this
// assembly. Each friend assembly has its own, and the compiler then reports that the two conflict (CS0436).
// ReSharper disable once InheritdocConsiderUsage - The summary of ValueType does not say what a change is.
internal readonly record struct ItemChange(int Index, object? Before, object? After)
{
    /// <summary>
    ///     Gets the position.
    /// </summary>
    public int Index { get; } = Index;

    /// <summary>
    ///     Gets the item before the update.
    /// </summary>
    public object? Before { get; } = Before;

    /// <summary>
    ///     Gets the item after the update.
    /// </summary>
    public object? After { get; } = After;
}
