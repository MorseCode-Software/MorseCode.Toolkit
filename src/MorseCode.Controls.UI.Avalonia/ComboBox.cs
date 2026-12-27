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
///         A combo box that binds <see cref="SelectingItemsControl.SelectedValue" />
///         and not <see cref="SelectedItem" /> works as the combo box of Avalonia. It
///         applies each change when it arrives. A combo box that binds both keeps a
///         selected item that arrives before its list, but it can write null back
///         before it selects that item.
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
    ///         This property is not the property of the base. When a new list and a
    ///         new selected item arrive together, this property changes one time, after
    ///         the control applied the two. The property of the base also changes for
    ///         each step between them.
    ///     </para>
    ///     <para>
    ///         XAML on this control names this property. A binding, a style, or a
    ///         listener that names
    ///         <see cref="SelectingItemsControl.SelectedItemProperty" /> uses the
    ///         property of the base. Such a binding does not apply the list and the
    ///         selected item together, and it can write a step back. A set through a
    ///         reference of the type
    ///         <see cref="global::Avalonia.Controls.ComboBox" /> does the same.
    ///     </para>
    /// </remarks>
    public new static readonly DirectProperty<ComboBox, object?> SelectedItemProperty =
        AvaloniaProperty.RegisterDirect<ComboBox, object?>(
            name: nameof(SelectedItem),
            getter: static box => box.SelectedItem,
            setter: static (box, value) => box.SelectedItem = value,
            unsetValue: null,
            defaultBindingMode: BindingMode.TwoWay,
            enableDataValidation: true);

    // True from the start of a batch until EndInit returns.
    private bool isBatching;

    // True while EndInit runs.
    private bool isEnding;

    // True while the base applies a change, and while this control raises the change of its selected item.
    private bool isChanging;

    // The index of the selected item at the start of the batch.
    private int indexAtStart;

    // The value of the last change that SelectedItemProperty raised.
    private object? raisedItem;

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
            // item in the list that it has now. While the control changes, the binding of this property can set the
            // value back. With a binding of SelectedValue too, a batch that starts then ends at the change of
            // SelectedValue, which is too early, and the base throws.
            if (!this.isChanging || !this.IsBound(property: SelectedValueProperty))
            {
                this.StartBatch();
            }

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
        if (change.Property == ItemsSourceProperty && !this.SelectsByValue && !this.SelectsByIndex)
        {
            this.StartBatch();
        }
        else if ((change.Property == SelectedValueProperty || change.Property == SelectedValueBindingProperty)
                 && !this.isEnding
                 && this.SelectsByValue
                 && !this.IsBound(property: SelectedItemProperty))
        {
            // The list can come before the binding of SelectedValue, for example in XAML with a data context that
            // is there already. With a binding of SelectedItem too, the batch goes on, because the item can wait for
            // its list.
            this.EndBatch();
        }

        if (change.Property == ItemsSourceProperty && !this.isBatching)
        {
            this.ForgetEarlierItems();
        }

        bool wasChanging = this.isChanging;
        this.isChanging = true;

        try
        {
            base.OnPropertyChanged(change: change);
        }
        finally
        {
            this.isChanging = wasChanging;
        }

        // In a batch, the base raises each step. The end of the batch raises only the result. A handler that
        // changes the control then starts a new batch, and does not run inside the EndInit of this one.
        if (change.Property == SelectingItemsControl.SelectedItemProperty && !this.isBatching)
        {
            this.RaiseSelectedItem();
            this.UpdateSelectionBoxItem();
        }
    }

    // EndInit clears SelectedValue when it applies the list, and loses a value that arrived in the batch. Thus,
    // the list of a combo box that selects by SelectedValue starts no batch.
    private bool SelectsByValue =>
        this.IsBound(property: SelectedValueProperty)
        || (this.SelectedValueBinding is not null && !this.IsBound(property: SelectedItemProperty));

    // In a batch, the selected index does not change until the end. A view model that sets the same index again for the
    // new list then changes nothing, and the end of the batch looks for the old item. Thus, the list of a combo box
    // that selects by SelectedIndex starts no batch.
    private bool SelectsByIndex =>
        this.IsBound(property: SelectedIndexProperty) && !this.IsBound(property: SelectedItemProperty);

    // Avalonia 11 shows the error of a binding for the property of the base only.
    /// <inheritdoc />
    protected override void UpdateDataValidation(AvaloniaProperty property, BindingValueType state, Exception? error) =>
        base.UpdateDataValidation(
            property: property == SelectedItemProperty ? SelectingItemsControl.SelectedItemProperty : property,
            state: state,
            error: error);

    // A layout can come before the next work of the dispatcher. That is so for the first layout of a window, and
    // for a template that a layout builds. Between BeginInit and EndInit, the control gets no style, thus it has
    // no size. The two values are here by the time of the measure, thus the batch can end.
    /// <inheritdoc />
    protected override Size MeasureCore(Size availableSize)
    {
        this.EndBatch();

        return base.MeasureCore(availableSize: availableSize);
    }

    // Avalonia applies each change when it arrives. When its list changes, it clears its selection, and then it
    // selects the item that it showed before, if the new list has that item. A two-way binding writes each of
    // these values back. When the selected item arrives before the list, it cannot find the item and loses it.
    // Between BeginInit and EndInit, the base holds the two values. EndInit applies the list and then the selected
    // item. When the new list does not have the old item, the property of the base changes to null between the two.
    // Thus, this control has a property of its own, which does not change in a batch.
    //
    // The end of the batch runs after the work that the dispatcher already has, at the same priority.
    // Each change that the current item gives thus joins the batch. Normal priority comes before the render.
    // A batch that starts in the render, which runs the layout, ends in the measure. Thus, no frame shows the
    // values of half a batch.
    private void StartBatch()
    {
        if (this.isBatching)
        {
            return;
        }

        this.isBatching = true;

        // The measure ends the batch, and a change of the two values does not always ask for one.
        this.InvalidateMeasure();
        this.BeginInit();
        this.indexAtStart = this.SelectedIndex;
#if !NET10_0_OR_GREATER
        Dispatcher.UIThread.Post(action: this.EndBatch, priority: DispatcherPriority.Normal);
#else
        this.Dispatcher.Post(action: this.EndBatch, priority: DispatcherPriority.Normal);
#endif
    }

    private void EndBatch()
    {
        // The measure ended the batch before the dispatcher did, or EndInit runs a layout. With an open list, it
        // scrolls to the selected item, and that scroll measures this control again.
        if (!this.isBatching || this.isEnding)
        {
            return;
        }

        this.isEnding = true;

        try
        {
            this.KeepSelectedItem();
            this.EndInit();
            this.UpdateSelectedValue();
            this.UpdateSelectionBoxItem();
        }
        finally
        {
            this.isBatching = false;
            this.isEnding = false;
        }

        this.RaiseSelectedItem();
    }

    // The base has its own record of selected items, and selects from it when it applies a list. After a change to a
    // list that also has the old item, the record can hold that item together with the selected one. A later list that
    // has only the old item would then select it again. A batch gives the base the item, and a list with no batch does
    // not. The base ignores the removal of an item that is not selected.
    //
    // The base makes the record when something reads it for the first time, and the record is then empty. When a first
    // list and its selection apply with no record, the item never goes into it, and the next list clears the selection.
    // The read of the record here comes before the first list applies, and it must do that for each combo box.
    private void ForgetEarlierItems()
    {
        object? item = this.SelectedItem;

        if (this.SelectedItems is not { } record || (item is null && this.SelectedIndex >= 0))
        {
            return;
        }

        for (int index = record.Count - 1; index >= 0; index--)
        {
            if (!Equals(objA: record[index: index], objB: item))
            {
                record.RemoveAt(index: index);
            }
        }
    }

    // With no new selected item in the batch, the base selects from its own record of selected items. That
    // record can hold an item from an earlier list, and a new list can have that item again. Thus, the batch
    // always gives the base the item. An index of -1 that came in the batch clears the selection, and the
    // base ignores that index when it also has an item.
    // An index that came before the first list has no item yet. The base keeps that index for the list, and an
    // item of null clears it.
    private void KeepSelectedItem()
    {
        if (this.SelectedIndex >= 0 && this.SelectedItem is null)
        {
            return;
        }

        if (this.SelectedIndex >= 0 || this.indexAtStart < 0)
        {
            base.SelectedItem = this.SelectedItem;
        }
    }

    // EndInit clears SelectedValue when it applies the list, and the base finds the value again only when the
    // selected item changes. The base also finds the value when SelectedValueBinding changes. Thus, the base gets
    // that change here, with the binding that the control has. A set of SelectedValue is not the same, because the
    // base then selects the first item with that value. When SelectedItem has a binding, the item decides, also when
    // SelectedValue has a binding too.
    private void UpdateSelectedValue()
    {
        if (!this.SelectsByValue || this.IsBound(property: SelectedItemProperty))
        {
            base.OnPropertyChanged(
                change: UnchangedValue(property: SelectedValueBindingProperty, value: this.SelectedValueBinding));
        }

        return;

        // The type of the binding is not the same in Avalonia 11 and Avalonia 12.
        AvaloniaPropertyChangedEventArgs<T> UnchangedValue<T>(AvaloniaProperty<T> property, T value) =>
            new(
                sender: this,
                property: property,
                oldValue: value,
                newValue: value,
                priority: BindingPriority.LocalValue);
    }

    // Avalonia ignores a new value of SelectionBoxItem that is equal to the old one. In a batch, the selected item
    // can change to an equal item with no step between, and the box then continues to show the old object. The same
    // occurs when the selection goes from an item to an equal one in the same list. The new object can have a different
    // text. A step through no selected item also updates the box, but a binding of
    // SelectedIndex then writes -1 back.
    private void UpdateSelectionBoxItem()
    {
        object? item = this.SelectedItem;
        object? shownItem = this.SelectionBoxItem;

        if (ReferenceEquals(objA: item, objB: shownItem) || !Equals(objA: item, objB: shownItem))
        {
            return;
        }

        this.SelectionBoxItem = null;
        this.SelectionBoxItem = item;
    }

    private bool IsBound(AvaloniaProperty property) =>
        BindingOperations.GetBindingExpressionBase(target: this, property: property) is not null;

    private void RaiseSelectedItem()
    {
        object? newItem = this.SelectedItem;
        object? oldItem = this.raisedItem;

        // Compare the references, as the base does. A new list can have a different object that is equal to the
        // old item, and the binding must get the new object.
        if (ReferenceEquals(objA: newItem, objB: oldItem))
        {
            return;
        }

        this.raisedItem = newItem;

        bool wasChanging = this.isChanging;
        this.isChanging = true;

        try
        {
            this.RaisePropertyChanged(property: SelectedItemProperty, oldValue: oldItem, newValue: newItem);
        }
        finally
        {
            this.isChanging = wasChanging;
        }
    }
}
