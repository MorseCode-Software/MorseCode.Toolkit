namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A view that binds to a <see cref="MaybeSelectionModel" /> with the two
///     converters.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of UserControl does not say what this view binds to.
internal sealed partial class MaybeSelectionView
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="MaybeSelectionView" /> class.
    /// </summary>
    /// <param name="model">The model that the view binds to.</param>
    // ReSharper disable once InheritdocConsiderUsage - The constructor of UserControl does not say what the view binds to.
    public MaybeSelectionView(MaybeSelectionModel model)
    {
        this.InitializeComponent();
        this.DataContext = model;
    }
}
