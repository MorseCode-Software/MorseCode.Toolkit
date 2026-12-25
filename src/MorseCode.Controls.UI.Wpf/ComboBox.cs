using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using JetBrains.Annotations;

namespace MorseCode.Controls.UI.Wpf;

/// <summary>
///     A combo box for views that bind to view models on SodaFlow. Use it in all
///     places that need a combo box, in place of the combo box of WPF.
/// </summary>
/// <remarks>
///     <para>
///         Bind <see cref="ItemsControl.ItemsSource" /> and
///         <see cref="Selector.SelectedItem" /> as on the combo box of WPF. This
///         control applies a new list and a new selected item together, when the two
///         arrive in one turn of the dispatcher.
///     </para>
///     <para>
///         The <see cref="System.Windows.Controls.ComboBox" /> of WPF applies each
///         change when it arrives. When the new list does not have the old item, it
///         writes back a null that the view model never chose. This control does
///         not.
///     </para>
///     <para>
///         Change the list and the selected item in one transaction. SodaFlow's
///         SynchronizationContextBindingScheduler sends all the changes of one
///         transaction in one turn of the dispatcher.
///     </para>
///     <para>
///         Until the end of the turn, <see cref="ItemsControl.Items" /> and
///         <see cref="ItemsControl.ItemsSource" /> have the old list. A list that
///         code sets with no binding applies immediately.
///     </para>
///     <para>
///         With no binding of <see cref="Selector.SelectedItem" />, or with one of
///         <see cref="Selector.SelectedValue" />, this control works as the combo box
///         of WPF. It applies each change when it arrives.
///     </para>
///     <para>
///         The control has the style that the application gives to the combo box of
///         WPF. To give this control a different style, set its
///         <see cref="FrameworkElement.Style" />.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of ComboBox does not say how this control applies its changes.
public class ComboBox : System.Windows.Controls.ComboBox
{
    // True from the arrival of a list until the control applies it.
    private bool isHoldingList;

    // True for the one coercion that applies the list.
    private bool isApplyingList;

    static ComboBox() =>
        ItemsSourceProperty.OverrideMetadata(
            forType: typeof(ComboBox),
            typeMetadata: new FrameworkPropertyMetadata(
                defaultValue: null,
                propertyChangedCallback: null,
                coerceValueCallback: static (target, list) => target is ComboBox box ? box.HoldList(list: list) : list));

    /// <summary>
    ///     Initializes a new instance of the <see cref="ComboBox" /> class.
    /// </summary>
    // WPF looks for a style with no key by the exact type of the control. Thus, it does not find the style that an
    // application gives to its combo boxes. With no such style, this gives the style of the theme.
    // ReSharper disable once InheritdocConsiderUsage - The constructor of ComboBox does not say which style this control has.
    public ComboBox() =>
        this.SetResourceReference(dp: StyleProperty, name: typeof(System.Windows.Controls.ComboBox));

    // The SelectedValue of WPF does not wait for a list that has the value. Thus, a value that arrives while the
    // control holds the list is lost.
    private bool CanHoldList =>
        this.IsBound(property: ItemsSourceProperty)
        && this.IsBound(property: SelectedItemProperty)
        && !this.IsBound(property: SelectedValueProperty);

    // A layout can come before the next work of the dispatcher. That is so for the first layout of a window, and
    // for a template that a layout builds. The two values are here by the time of the measure.
    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        this.ApplyList();

        return base.MeasureOverride(constraint: constraint);
    }

    // When the list changes, WPF clears a selected item that the new list does not have, and a two-way binding
    // writes that null back. When the selected item arrives first, WPF keeps it until a list has it, and shows the
    // old item until then. Thus, the selected item must arrive first, and this control makes the list wait for it.
    //
    // A coercion that gives the old list makes the property hold the new one. WPF keeps the value of the binding, and
    // coerces it again when the control asks.
    //
    // The end of the wait runs after the work that the dispatcher already has, at the same priority. Each change
    // that the current item gives thus comes before the list. Normal priority comes before the render, thus no
    // frame shows the new selected item with the old list.
    private object? HoldList(object? list)
    {
        if (this.isApplyingList)
        {
            // A handler of the change can give the next list, and the control must hold that one.
            this.isApplyingList = false;

            return list;
        }

        if (!this.isHoldingList && this.CanHoldList && !ReferenceEquals(objA: list, objB: this.ItemsSource))
        {
            this.isHoldingList = true;

            // The measure applies the list, and a change of the two values does not always ask for one.
            this.InvalidateMeasure();
            this.Dispatcher.BeginInvoke(priority: DispatcherPriority.Normal, method: new Action(this.ApplyList));
        }

        return this.isHoldingList ? this.ItemsSource : list;
    }

    private void ApplyList()
    {
        // The measure applied the list before the dispatcher did.
        if (!this.isHoldingList)
        {
            return;
        }

        this.isHoldingList = false;
        this.isApplyingList = true;
        this.CoerceValue(dp: ItemsSourceProperty);
    }

    private bool IsBound(DependencyProperty property) =>
        BindingOperations.GetBindingExpressionBase(target: this, dp: property) is not null;
}
