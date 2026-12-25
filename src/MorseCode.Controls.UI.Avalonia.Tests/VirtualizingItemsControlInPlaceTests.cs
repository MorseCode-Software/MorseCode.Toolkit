using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks that a shown <see cref="VirtualizingItemsControl" /> keeps the container of a position
///     whose item changes, and that the list then stays at its position.
/// </summary>
public sealed class VirtualizingItemsControlInPlaceTests
{
    private const string PlaceholderText = "placeholder";

    [Test]
    public Task ARowThatChangesKeepsItsContainerAndItsView() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                model.Give(value: Given(first: 0, count: 10));
                using ShownVirtual shown = new(model: model, buffer: 0);

                List<Control> containers = Containers(shown: shown);
                List<Control?> views = Views(shown: shown);
                int built = shown.RowViewsBuilt;
                int prepared = 0;
                shown.List.ContainerPrepared += (_, _) => prepared++;

                // Each position gets a different row object.
                model.Give(value: Given(first: 100, count: 10));
                shown.Settle();

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 100, count: 10), ordering: CollectionOrdering.Matching);

                await Assert.That(AreTheSame(first: Containers(shown: shown), second: containers)).IsTrue();

                await Assert.That(AreTheSame(first: Views(shown: shown), second: views)).IsTrue();

                await Assert.That(shown.RowViewsBuilt - built).IsEqualTo(expected: 0);
                await Assert.That(prepared).IsEqualTo(expected: 0);
            });

    [Test]
    public Task ARowThatArrivesAtAPlaceholderBuildsOneViewInTheSameContainer() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                model.Give(value: VirtualRows.Empty with { TotalCount = 1000 });
                using ShownVirtual shown = new(model: model, buffer: 0);

                List<Control> containers = Containers(shown: shown);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(
                        expected: Enumerable.Repeat(element: PlaceholderText, count: 10),
                        ordering: CollectionOrdering.Matching);

                model.Give(value: Given(first: 0, count: 10));
                shown.Settle();

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 0, count: 10), ordering: CollectionOrdering.Matching);

                await Assert.That(AreTheSame(first: Containers(shown: shown), second: containers)).IsTrue();

                await Assert.That(shown.RowViewsBuilt).IsEqualTo(expected: 10);
                await Assert.That(shown.PlaceholdersInRowViews).IsEqualTo(expected: 0);
            });

    [Test]
    public Task ARowThatLeavesShowsAPlaceholderInTheSameContainer() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                model.Give(value: Given(first: 0, count: 10));
                using ShownVirtual shown = new(model: model, buffer: 0);

                List<Control> containers = Containers(shown: shown);
                int built = shown.RowViewsBuilt;

                // The first five positions keep their row objects, and the other five get a placeholder.
                model.Give(value: shown.List.Rows with { Items = [.. shown.List.Rows.Items.Take(count: 5)] });
                shown.Settle();

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(
                        expected:
                        [
                            .. Rows(first: 0, count: 5), .. Enumerable.Repeat(element: PlaceholderText, count: 5)
                        ],
                        ordering: CollectionOrdering.Matching);

                await Assert.That(AreTheSame(first: Containers(shown: shown), second: containers)).IsTrue();

                await Assert.That(shown.RowViewsBuilt - built).IsEqualTo(expected: 0);
                await Assert.That(shown.PlaceholdersInRowViews).IsEqualTo(expected: 0);
            });

    // A control is its own container, thus the control cannot give its container a different item.
    // The list then raises the event that makes Avalonia build the container again.
    [Test]
    public Task AnItemThatIsAControlIsReplacedThroughThePanel() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                VirtualRows rows = Given(first: 0, count: 10);
                model.Give(value: rows);
                using ShownVirtual shown = new(model: model, buffer: 0);

                List<Control> containers = Containers(shown: shown);
                List<int> replaced = [];

                if (shown.List.ItemsSource is INotifyCollectionChanged items)
                {
                    items.CollectionChanged +=
                        (_, args) =>
                        {
                            if (args.Action == NotifyCollectionChangedAction.Replace)
                            {
                                replaced.Add(item: args.NewStartingIndex);
                            }
                        };
                }

                TextBlock control = new() { Text = "a control", Height = 20 };

                model.Give(
                    value: rows with
                    {
                        Items = [.. rows.Items.Take(count: 3), control, .. rows.Items.Skip(count: 4)]
                    });

                shown.Settle();

                await Assert.That(replaced).IsEquivalentTo(expected: [3], ordering: CollectionOrdering.Matching);
                await Assert.That(shown.List.ContainerFromIndex(index: 3)).IsSameReferenceAs(expected: control);

                await Assert.That(
                        AreTheSame(
                            first: Containers(shown: shown).Where(predicate: static (_, index) => index != 3),
                            second: containers.Where(predicate: static (_, index) => index != 3)))
                    .IsTrue();

                model.Give(value: rows);
                shown.Settle();

                await Assert.That(replaced).IsEquivalentTo(expected: [3, 3], ordering: CollectionOrdering.Matching);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 0, count: 10), ordering: CollectionOrdering.Matching);
            });

    // Each of these edits gives the control a new position. The list raises one event for each position whose
    // item changes, thus the panel removes the control from its old position.
    [Test]
    [Arguments(Edit.RemoveTheFirstRow, 2)]
    [Arguments(Edit.InsertARowAtTheStart, 4)]
    [Arguments(Edit.SwapWithTheNextRow, 4)]
    public Task AnItemThatIsAControlShowsAtItsNewPosition(Edit edit, int newPosition) =>
        TestApplication.Run(
            test: async () =>
            {
                GivenRowsModel model = new();
                TextBlock control = new() { Text = "a control", Height = 20 };

                object?[] rows = [.. Given(first: 0, count: 10).Items];
                rows[3] = control;
                model.Give(value: new VirtualRows(TotalCount: rows.Length, Offset: 0, Items: rows));
                using ShownVirtual shown = new(model: model, buffer: 0);

                await Assert.That(control.IsAttachedToVisualTree()).IsTrue();

                object?[] edited =
                    edit switch
                    {
                        Edit.RemoveTheFirstRow => [.. rows.Skip(count: 1)],
                        Edit.InsertARowAtTheStart => [new VirtualRow(Position: 100), .. rows],
                        _ => [.. rows.Take(count: 3), rows[4], control, .. rows.Skip(count: 5)]
                    };

                model.Give(value: new VirtualRows(TotalCount: edited.Length, Offset: 0, Items: edited));
                shown.Settle();

                await Assert.That(control.IsAttachedToVisualTree()).IsTrue();
                await Assert.That(control.IsVisible).IsTrue();

                await Assert.That(shown.List.ContainerFromIndex(index: newPosition))
                    .IsSameReferenceAs(expected: control);

                await Assert.That(control.Bounds.Top).IsEqualTo(expected: newPosition * 20);
            });

    // A row that is a ContentControl is its own container. Before, the control set the row template as
    // the template of that control. The presenter of the control then showed a row view and not its own
    // content.
    [Test]
    public Task ARowThatIsAContentControlKeepsItsOwnContent() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                using ShownVirtual shown = new(model: model, buffer: 0);

                Button button = new() { Content = "OK", Height = 20 };
                TextBlock inside = new() { Text = "inside" };
                UserControl view = new() { Content = inside, Height = 20 };
                int built = shown.RowViewsBuilt;

                model.Give(value: new VirtualRows(TotalCount: 2, Offset: 0, Items: [button, view]));
                shown.Settle();

                await Assert.That(shown.List.ContainerFromIndex(index: 0)).IsSameReferenceAs(expected: button);
                await Assert.That(shown.List.ContainerFromIndex(index: 1)).IsSameReferenceAs(expected: view);
                await Assert.That(button.ContentTemplate).IsNull();
                await Assert.That(view.ContentTemplate).IsNull();
                await Assert.That((button.Presenter?.Child as TextBlock)?.Text).IsEqualTo(expected: "OK");
                await Assert.That(view.Presenter?.Child).IsSameReferenceAs(expected: inside);
                await Assert.That(shown.RowViewsBuilt - built).IsEqualTo(expected: 0);
            });

    // The template of a row that is a ContentControl belongs to that row, as its content does.
    [Test]
    public Task ARowThatIsAContentControlKeepsItsOwnTemplate() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                using ShownVirtual shown = new(model: model, buffer: 0);

                FuncDataTemplate<string> template =
                    new(build: static (text, _) => new TextBlock { Text = "own " + text }, supportsRecycling: false);

                Button button = new() { Content = "OK", ContentTemplate = template, Height = 20 };

                model.Give(value: new VirtualRows(TotalCount: 1, Offset: 0, Items: [button]));
                shown.Settle();

                await Assert.That(button.ContentTemplate).IsSameReferenceAs(expected: template);
                await Assert.That((button.Presenter?.Child as TextBlock)?.Text).IsEqualTo(expected: "own OK");
            });

    // The rows are higher than the placeholders, and the list came to its position by a jump. Before
    // the control kept its containers, the panel removed each of them at an edit above the rows. It
    // then estimated a different part of the list, and the view model sent rows for that part.
    [Test]
    [Arguments(0)]
    [Arguments(10)]
    public Task ARemovedKeyAboveHigherRowsKeepsTheListAtItsPosition(int buffer) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = new(model: model, buffer: buffer, rowHeight: 40, placeholderHeight: 20);

                shown.Scroller.Offset = new Vector(x: 0, y: 5000);
                shown.Settle();

                // The list of 1,000 rows of 40 is 40,000 high, thus 5,000 is position 125.
                await Assert.That(shown.Shown().Select(selector: static pair => pair.Position).ToList())
                    .IsEquivalentTo(
                        expected: Enumerable.Range(start: 125, count: 5),
                        ordering: CollectionOrdering.Matching);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 125, count: 5), ordering: CollectionOrdering.Matching);

                int before = model.RowsValues;
                shown.WatchLayouts();

                model.Remove(key: 0);
                shown.Settle();

                await Assert.That(model.RowsValues - before).IsEqualTo(expected: 1);
                await Assert.That(shown.TextsAtLayouts).IsNotEmpty();
                await Assert.That(shown.TextsAtLayouts).DoesNotContain(expected: PlaceholderText);

                await Assert.That(shown.Shown().Select(selector: static pair => pair.Position).ToList())
                    .IsEquivalentTo(
                        expected: Enumerable.Range(start: 125, count: 5),
                        ordering: CollectionOrdering.Matching);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 126, count: 5), ordering: CollectionOrdering.Matching);
            });

    // A view model can make a new row object for each position at each answer. Before the control
    // kept its containers, each answer then replaced each container. With rows higher than the
    // placeholders, the panel estimated a different part of the list after each answer, without end.
    [Test]
    public Task AViewModelThatMakesNewRowObjectsSettlesAfterAJump() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000) { MakesNewRows = true };
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 40, placeholderHeight: 20);

                shown.Scroller.Offset = new Vector(x: 0, y: 5000);
                shown.Settle();

                // At the start, ten placeholders show, and then five rows. After the jump, each
                // placeholder takes the height of a row. Thus, the control reports one range there.
                await Assert.That(model.Writes)
                    .IsEquivalentTo(
                        expected:
                        [
                            new ItemRange(First: 0, Count: 10),
                            new ItemRange(First: 0, Count: 5),
                            new ItemRange(First: 125, Count: 5)
                        ],
                        ordering: CollectionOrdering.Matching);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 125, count: 5), ordering: CollectionOrdering.Matching);
            });

    // The focus is state of the container, thus it stays at the position and goes to the next row.
    // Before the control kept its containers, the panel removed the container, and the focus left
    // the list.
    [Test]
    public Task TheFocusStaysInItsContainerWhenTheRowOfThePositionChanges() =>
        TestApplication.Run(
            test: static async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = new(model: model, buffer: 0);

                Control container = Containers(shown: shown)[index: 3];
                container.Focusable = true;
                container.Focus();

                await Assert.That(container.IsFocused).IsTrue();

                model.Remove(key: 0);
                shown.Settle();

                await Assert.That(container.IsFocused).IsTrue();
                await Assert.That(shown.List.ContainerFromIndex(index: 3)).IsSameReferenceAs(expected: container);
                await Assert.That(Texts(shown: shown)[index: 3]).IsEqualTo(expected: "Row 4");
            });

    // The panel keeps the container of the row with the focus when the row leaves the screen. That container
    // is outside the range that the panel shows, and it must get the new row too.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task ARowWithTheFocusThatChangesOffTheScreenShowsItsNewRow(bool usesThePanelOfAvalonia) =>
        TestApplication.Run(
            test: async () =>
            {
                GivenRowsModel model = new();

                using ShownVirtual shown =
                    new(
                        model: model,
                        buffer: 0,
                        panel: () =>
                            usesThePanelOfAvalonia ? new VirtualizingStackPanel() : new VirtualizingRowPanel());

                model.Give(value: Given(first: 0, count: 1000));
                shown.Settle();

                Control container = Containers(shown: shown)[index: 3];
                container.Focusable = true;
                container.Focus();

                shown.List.ScrollIntoView(index: 500);
                shown.Settle();

                await Assert.That(shown.Shown().Any(predicate: static pair => pair.Position < 100)).IsFalse();
                await Assert.That(shown.List.ContainerFromIndex(index: 3)).IsSameReferenceAs(expected: container);

                model.Give(value: Given(first: 2000, count: 1000));

                await Assert.That((container.DataContext as VirtualRow)?.Position).IsEqualTo(expected: 2003);
            });

    // The control finds the positions that have a container before it shows the first new row. A new row can take the
    // container of a later position away. Here, a row that leaves gives the focus to a different row, and the panel
    // then keeps no container for the row off the screen that had the focus.
    [Test]
    public Task ARowThatLeavesCanTakeTheContainerOfALaterPositionAway() =>
        TestApplication.Run(
            test: static async () =>
            {
                TextBlock leaving = new() { Text = "a control", Height = 20 };
                object?[] rows = [.. Given(first: 0, count: 1000).Items];
                rows[3] = leaving;

                GivenRowsModel model = new();
                using ShownVirtual shown = new(model: model, buffer: 0);
                model.Give(value: new VirtualRows(TotalCount: rows.Length, Offset: 0, Items: rows));
                shown.List.ScrollIntoView(index: 500);
                shown.Settle();

                Control? focused = shown.List.ContainerFromIndex(index: 500);
                focused?.Focusable = true;
                focused?.Focus();
                shown.List.ScrollIntoView(index: 0);
                shown.Settle();

                await Assert.That(focused).IsNotNull();
                await Assert.That(shown.List.ContainerFromIndex(index: 500)).IsSameReferenceAs(expected: focused);

                Control next = Containers(shown: shown)[index: 1];
                next.Focusable = true;
                leaving.DetachedFromVisualTree += (_, _) => next.Focus();

                model.Give(value: Given(first: 2000, count: 1000));

                await Assert.That(next.IsFocused).IsTrue();
                await Assert.That(shown.List.ContainerFromIndex(index: 500)).IsNull();

                shown.Settle();

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(expected: Rows(first: 2000, count: 10), ordering: CollectionOrdering.Matching);
            });

    // A source can give a row for each position of a long list. An edit must not read them all, because it
    // runs on the UI thread.
    [Test]
    public Task AnEditOfAWholeListReadsOnlyTheRowsThatHaveAContainer() =>
        TestApplication.Run(
            test: static async () =>
            {
                const int count = 10_000;

                ReadCountingList before = new(items: Given(first: 0, count: count).Items);
                ReadCountingList after = new(items: Given(first: count, count: count).Items);

                GivenRowsModel model = new();
                using ShownVirtual shown = new(model: model, buffer: 0);
                model.Give(value: new VirtualRows(TotalCount: count, Offset: 0, Items: before));
                shown.Settle();

                int readsBefore = before.ItemReads + after.ItemReads;
                model.Give(value: new VirtualRows(TotalCount: count, Offset: 0, Items: after));

                await Assert.That(Texts(shown: shown)[index: 0]).IsEqualTo(expected: $"Row {count}");
                await Assert.That(before.ItemReads + after.ItemReads - readsBefore).IsLessThan(maximum: 200);
            });

    /// <summary>
    ///     An edit that gives a row a new position.
    /// </summary>
    public enum Edit
    {
        /// <summary>The first row leaves the list.</summary>
        RemoveTheFirstRow,

        /// <summary>A new row comes before the first row.</summary>
        InsertARowAtTheStart,

        /// <summary>The row and the row after it change places.</summary>
        SwapWithTheNextRow
    }

    // The rows for a number of positions in sequence, from the first position of a list of 1,000. The
    // row of a position shows the number that the position has plus the first number.
    private static VirtualRows Given(int first, int count) =>
        new(
            TotalCount: 1000,
            Offset: 0,
            Items:
            [
                .. Enumerable.Range(start: first, count: count)
                    .Select(selector: static position => new VirtualRow(Position: position))
            ]);

    private static List<string> Rows(int first, int count) =>
        [.. Enumerable.Range(start: first, count: count).Select(selector: static key => $"Row {key}")];

    private static List<string> Texts(ShownVirtual shown) =>
        [.. shown.Shown().Select(selector: static pair => pair.Text)];

    private static List<Control> Containers(ShownVirtual shown) =>
    [
        .. shown.List.GetRealizedContainers()
            .OrderBy(keySelector: container => shown.List.IndexFromContainer(container: container))
    ];

    // An assertion of TUnit compares two controls by their members. For these tests, the two must be
    // the same object.
    private static bool AreTheSame(IEnumerable<Control?> first, IEnumerable<Control?> second) =>
        first.SequenceEqual(second: second, comparer: SameObjectComparer.Instance);

    private static List<Control?> Views(ShownVirtual shown) =>
        [.. Containers(shown: shown).Select(selector: static container => (container as ContentPresenter)?.Child)];
}
