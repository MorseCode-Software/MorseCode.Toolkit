namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A <see cref="ComboBox" /> with its bindings in markup. It binds to a
///     <see cref="SelectionModel" />.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of ComboBox does not say what this one binds to.
internal sealed partial class BoundComboBox
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="BoundComboBox" /> class.
    /// </summary>
    // ReSharper disable once InheritdocConsiderUsage - The constructor of ComboBox does not say what loads the markup.
    public BoundComboBox() => this.InitializeComponent();
}
