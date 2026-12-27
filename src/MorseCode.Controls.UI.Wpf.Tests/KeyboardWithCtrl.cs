using System.Windows.Input;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A keyboard for a key that a test presses. Its Ctrl key is down or up as the test says. The
///     keyboard of WPF reads the keys of the computer.
/// </summary>
/// <param name="isCtrlDown">A value that says if the Ctrl key is down.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of KeyboardDevice does not say which keys are down.
internal sealed class KeyboardWithCtrl(in bool isCtrlDown) : KeyboardDevice(inputManager: InputManager.Current)
{
    private readonly bool isCtrlDown = isCtrlDown;

    /// <inheritdoc />
    protected override KeyStates GetKeyStatesFromSystem(Key key) =>
        this.isCtrlDown && key == Key.LeftCtrl ? KeyStates.Down : KeyStates.None;
}
