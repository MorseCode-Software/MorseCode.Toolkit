using System;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Makes a view that has markup, one at a time.
/// </summary>
internal static class Markup
{
    // WPF reads the markup of each view from one package in memory, and two threads cannot read from it at the same
    // time. An application has one thread for its views, but each test here has its own.
    // ReSharper disable once ChangeFieldTypeToSystemThreadingLock - The project also targets .NET 4.7.2 and .NET 8, which do not have System.Threading.Lock.
    private static readonly object Lock = new();

    /// <summary>
    ///     Makes a view while no other test makes one.
    /// </summary>
    /// <typeparam name="T">The type of the view.</typeparam>
    /// <param name="make">Makes the view.</param>
    /// <returns>The view.</returns>
    public static T Load<T>(Func<T> make)
    {
        lock (Lock)
        {
            return make();
        }
    }
}
