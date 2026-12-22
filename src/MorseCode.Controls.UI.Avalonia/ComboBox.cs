using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Threading;
using JetBrains.Annotations;

namespace MorseCode.Controls.UI.Avalonia;

/// <summary>
///     A combo box for views that bind to view models on SodaFlow. Use it in all
///     places that need a combo box, in place of the combo box of Avalonia.
/// </summary>
/// <remarks>
///     <para>
///         Bind <see cref="ItemsControl.ItemsSource" /> and
///         <see cref="SelectedItem" /> as on the combo box of Avalonia. This control
///         applies a new list and a new selected item together, when the two arrive
///         in one turn of the dispatcher.
///     </para>
///     <para>
///         The <see cref="global::Avalonia.Controls.ComboBox" /> of Avalonia applies
///         each change when it arrives. Between two changes, it can write back a
///         value that the view model never chose. This control does not.
///     </para>
///     <para>
///         Change the list and the selected item in one transaction. SodaFlow's
///         SynchronizationContextBindingScheduler sends all the changes of one
///         transaction in one turn of the dispatcher.
///     </para>
///     <para>
///         A selection that the user makes goes back through the binding, as on a
///         usual combo box. A selected item that the list does not have selects no
///         item, and the binding writes null back, also as on a usual combo box.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of ComboBox does not say how this control applies its changes.
public class ComboBox : global::Avalonia.Controls.ComboBox
{
    /// <summary>
    ///     Defines the <see cref="SelectedItem" /> property.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This property and the property of the base are the same property for
    ///         styles and notifications. A binding sets the value through the property
    ///         that it names. Thus, only a binding that names this property applies
    ///         the list and the selected item together.
    ///     </para>
    ///     <para>
    ///         XAML on this control names this property. A binding that code makes
    ///         with <see cref="SelectingItemsControl.SelectedItemProperty" /> goes to
    ///         the base, and does not. A set through a reference of the type
    ///         <see cref="global::Avalonia.Controls.ComboBox" /> does the same.
    ///     </para>
    /// </remarks>
    public new static readonly DirectProperty<ComboBox, object?> SelectedItemProperty =
        SelectingItemsControl.SelectedItemProperty.AddOwner<ComboBox>(
            getter: static box => box.SelectedItem,
            setter: static (box, value) => box.SelectedItem = value,
            unsetValue: null,
            defaultBindingMode: BindingMode.TwoWay,
            enableDataValidation: true);

    // True from the start of a batch until the end that the dispatcher runs.
    private bool isBatching;

    /// <summary>
    ///     Gets or sets the selected item.
    /// </summary>
    /// <remarks>
    ///     A change to this property and a change to
    ///     <see cref="ItemsControl.ItemsSource" /> that arrive in one turn of the
    ///     dispatcher apply together.
    /// </remarks>
    public new object? SelectedItem
    {
        get => base.SelectedItem;
        set
        {
            // The batch must start before the base gets the value, because the base looks for the
            // item in the list that it has now.
            this.StartBatch();
            base.SelectedItem = value;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The themes style a combo box, and this control looks like one.
    /// </remarks>
    protected override Type StyleKeyOverride => typeof(global::Avalonia.Controls.ComboBox);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        // The batch must start before the base applies the list, because the base clears the
        // selection when it applies it.
        if (change.Property == ItemsSourceProperty)
        {
            this.StartBatch();
        }

        base.OnPropertyChanged(change: change);
    }

    // Avalonia applies each change when it arrives. When its list changes, it clears its selection, and then it
    // selects the item that it showed before, if the new list has that item. A two-way binding writes each of
    // these values back. When the selected item arrives before the list, it cannot find the item and loses it.
    // Between BeginInit and EndInit, the base holds the two values, applies them together, and writes nothing back.
    //
    // The end of the batch runs after the work that the dispatcher already has, at the same priority.
    // Each change that the current item gives thus joins the batch. Normal priority comes before
    // the render, thus no frame shows the values of half a batch.
    private void StartBatch()
    {
        if (this.isBatching)
        {
            return;
        }

        this.isBatching = true;
        this.BeginInit();
#if !NET10_0_OR_GREATER
        Dispatcher.UIThread.Post(action: this.EndBatch, priority: DispatcherPriority.Normal);
#else
        this.Dispatcher.Post(action: this.EndBatch, priority: DispatcherPriority.Normal);
#endif
    }

    private void EndBatch()
    {
        try
        {
            this.EndInit();
        }
        finally
        {
            this.isBatching = false;
        }
    }
}
