using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace MorseCode.Controls.UI.Wpf;

/// <summary>
///     The content of each container of a <see cref="VirtualizingItemsControl" />. It shows a row with
///     the row template of the control, or a placeholder with the placeholder template.
/// </summary>
/// <remarks>
///     <para>
///         A container shows rows and placeholders in turn. With one presenter for the two, each change
///         between them is a change of the template, and WPF then drops the row view. A jump in a long list
///         shows placeholders first. Thus, it would build each row view again.
///     </para>
///     <para>
///         This element has one presenter for each of the two, and hides the one that does not show. The
///         row view stays, and shows the next row.
///     </para>
/// </remarks>
// ReSharper disable once InheritdocConsiderUsage - The summary of FrameworkElement does not say what this element shows.
internal sealed class RowPresenter : FrameworkElement
{
    // The placeholder when the app gives no template. Without a template, WPF shows the name of the placeholder type.
    //
    // An empty line of text. The panel makes containers until they fill its length. Thus, a placeholder with no size
    // in the direction of the panel gets a container for each position. A line of text has the height of its font, and
    // no width. The font size gives it a width.
    private static readonly DataTemplate DefaultPlaceholderTemplate = MakeDefaultPlaceholderTemplate();

    /// <summary>
    ///     Defines the property for the item to show.
    /// </summary>
    private static readonly DependencyProperty ItemProperty =
        DependencyProperty.Register(
            name: "Item",
            propertyType: typeof(object),
            ownerType: typeof(RowPresenter),
            typeMetadata: new FrameworkPropertyMetadata(
                defaultValue: null,
                flags: FrameworkPropertyMetadataOptions.AffectsMeasure,
                propertyChangedCallback: static (target, args) =>
                {
                    if (target is RowPresenter presenter)
                    {
                        presenter.Show(item: args.NewValue);
                    }
                }));

    private VirtualizingItemsControl? owner;
    private ContentPresenter? row;
    private ContentPresenter? placeholder;

    /// <summary>
    ///     Gets the template that puts a <see cref="RowPresenter" /> in a container, with the content of
    ///     the container as its item.
    /// </summary>
    public static DataTemplate Template { get; } = MakeTemplate();

    /// <inheritdoc />
    protected override int VisualChildrenCount => (this.row is null ? 0 : 1) + (this.placeholder is null ? 0 : 1);

    /// <inheritdoc />
    protected override Visual GetVisualChild(int index) =>
        (index, this.row, this.placeholder) switch
        {
            (0, { } first, _) => first,
            (0, null, { } first) => first,
            (1, not null, { } second) => second,
            _ => throw new ArgumentOutOfRangeException(paramName: nameof(index))
        };

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        this.row?.Measure(availableSize: availableSize);
        this.placeholder?.Measure(availableSize: availableSize);

        // The one that is collapsed has no size.
        Size rowSize = this.row?.DesiredSize ?? default;
        Size placeholderSize = this.placeholder?.DesiredSize ?? default;

        return new Size(
            width: Math.Max(val1: rowSize.Width, val2: placeholderSize.Width),
            height: Math.Max(val1: rowSize.Height, val2: placeholderSize.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        this.row?.Arrange(finalRect: new Rect(size: finalSize));
        this.placeholder?.Arrange(finalRect: new Rect(size: finalSize));

        return finalSize;
    }

    private static DataTemplate MakeTemplate()
    {
        FrameworkElementFactory presenter = new(type: typeof(RowPresenter));

        // ContentPresenter and ContentControl have the same property for their content.
        presenter.SetValue(
            dp: ItemProperty,
            value: new TemplateBindingExtension(property: ContentPresenter.ContentProperty));

        DataTemplate template = new() { VisualTree = presenter };
        template.Seal();

        return template;
    }

    private static DataTemplate MakeDefaultPlaceholderTemplate()
    {
        FrameworkElementFactory line = new(type: typeof(TextBlock));

        line.SetBinding(
            dp: MinWidthProperty,
            binding: new Binding
            {
                Path = new PropertyPath(path: nameof(TextBlock.FontSize)),
                RelativeSource = RelativeSource.Self
            });

        DataTemplate template = new() { VisualTree = line };
        template.Seal();

        return template;
    }

    private void Show(object? item)
    {
        // The control gives this item to a container that left the screen. With this content, WPF keeps the row view and
        // ends its bindings to the row.
        if (ReferenceEquals(objA: item, objB: BindingOperations.DisconnectedSource))
        {
            this.row?.Content = BindingOperations.DisconnectedSource;

            return;
        }

        this.owner ??= this.FindOwner();

        if (item is RowPlaceholder)
        {
            this.LeaveRow();
            this.placeholder ??= this.Add(presenter: this.MakePlaceholder());
            this.placeholder.Visibility = Visibility.Visible;

            return;
        }

        this.row ??= this.Add(presenter: new ContentPresenter());

        // A row that is an element shows as it is. No template applies to it, as in each items control of WPF.
        bool isElement = item is UIElement;
        this.row.ContentTemplate = isElement ? null : this.owner?.ItemTemplate;
        this.row.ContentTemplateSelector = isElement ? null : this.owner?.ItemTemplateSelector;
        this.row.ContentStringFormat = this.owner?.ItemStringFormat;
        this.row.Content = item;
        this.row.Visibility = Visibility.Visible;

        this.placeholder?.Visibility = Visibility.Collapsed;
    }

    // The container is not always the parent of this element. A ContentControl has its content in a template of its
    // own.
    private VirtualizingItemsControl? FindOwner()
    {
        DependencyObject? element = this;

        while (element is not (null or VirtualizingItemsControl))
        {
            element = VisualTreeHelper.GetParent(reference: element);
        }

        return element as VirtualizingItemsControl;
    }

    private void LeaveRow()
    {
        if (this.row is null)
        {
            return;
        }

        this.row.Content = BindingOperations.DisconnectedSource;
        this.row.Visibility = Visibility.Collapsed;

        if (this.owner is { RecyclesRowViews: false })
        {
            this.RemoveVisualChild(child: this.row);
            this.row = null;
        }
    }

    private ContentPresenter Add(ContentPresenter presenter)
    {
        this.AddVisualChild(child: presenter);

        return presenter;
    }

    // The app can change the template of the placeholders at any time.
    private ContentPresenter MakePlaceholder()
    {
        ContentPresenter presenter = new() { Content = RowPlaceholder.Instance };

        presenter.SetBinding(
            dp: ContentPresenter.ContentTemplateProperty,
            binding: new Binding
            {
                Path = new PropertyPath(parameter: VirtualizingItemsControl.PlaceholderTemplateProperty),
                Source = this.owner,
                TargetNullValue = DefaultPlaceholderTemplate
            });

        return presenter;
    }
}
