using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;
#if !NET10_0_OR_GREATER
using ReflectionBinding = Avalonia.Data.Binding;
#endif

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks that a <see cref="ComboBox" /> applies a new list and a new
///     selected item together, and writes nothing back while it applies them.
/// </summary>
public sealed class ComboBoxTests
{
    private static readonly string[] AllItems = ["A", "B", "C", "D"];

    [Test]
    public Task AListAndThenItsSelectedItemInOneItemApplyTogether() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.InCode(model: model);

                model.Post(Change.Items("None", "A", "B"), Change.Selected(value: "B"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(model.Selected).IsEqualTo(expected: "B");
            });

    [Test]
    public Task ASelectedItemBeforeItsListInOneItemIsKept() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.InCode(model: model);

                model.Post(Change.Selected(value: "B"), Change.Items("None", "A", "B"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(model.Selected).IsEqualTo(expected: "B");
            });

    // A binding sets the value through the property that it names. Thus, a binding that names the
    // property of the base goes to the base, and starts no batch. The docs tell you to name the property
    // of this control in code. If this test fails, a binding now finds the property of the control, and
    // the docs must change.
    [Test]
    public Task ABindingThatNamesThePropertyOfTheBaseDoesNotBatch() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.InCodeThroughTheBase(model: model);

                model.Post(Change.Selected(value: "B"), Change.Items("None", "A", "B"));
                Shown.Settle();

                await Assert.That(model.Writes)
                    .IsEquivalentTo(expected: ["null"], ordering: CollectionOrdering.Matching);

                await Assert.That(shown.Box.SelectedItem).IsNull();
            });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task AListWithoutTheOldItemAndItsSelectedItemWriteNothing(bool listFirst) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);

                Change items = Change.Items("C", "D");
                Change selected = Change.Selected(value: "D");
                model.Post(listFirst ? [items, selected] : [selected, items]);
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "D");
                await Assert.That(model.Selected).IsEqualTo(expected: "D");
            });

    [Test]
    public Task ThePropertyChangesOneTimeForABatch() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);
                List<string> changes = [];

                shown.Box.PropertyChanged +=
                    (_, change) =>
                    {
                        if (change.Property == ComboBox.SelectedItemProperty)
                        {
                            changes.Add(item: $"{change.OldValue ?? "null"} to {change.NewValue ?? "null"}");
                        }
                    };

                model.Post(Change.Items("C", "D"), Change.Selected(value: "D"));
                Shown.Settle();
                model.Post(Change.Items("A", "B"));
                Shown.Settle();

                await Assert.That(changes)
                    .IsEquivalentTo(expected: ["B to D", "D to null"], ordering: CollectionOrdering.Matching);
            });

    // A view model that loads its list again often gets new objects that are equal to the old ones. The view
    // model must then get the object that is in the new list. Two Version objects with the same numbers are equal.
    [Test]
    public Task AnEqualItemOfANewListGoesToTheViewModel() =>
        TestApplication.Run(
            test: static async () =>
            {
                Version oldItem = new(major: 2, minor: 0);
                Version newItem = new(major: 2, minor: 0);
                Version[] oldItems = [new(major: 1, minor: 0), oldItem];
                Version[] newItems = [new(major: 1, minor: 0), newItem];
                VersionModel model = new();
                ComboBox box = new() { DataContext = model, ItemsSource = oldItems };
                model.Selected = oldItem;

                box.Bind(
                    property: ComboBox.SelectedItemProperty,
                    binding: new ReflectionBinding(path: "Selected") { Mode = BindingMode.TwoWay });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();
                object? itemAtTheStart = box.SelectedItem;

                box.ItemsSource = newItems;
                Shown.Settle();
                window.Close();

                await Assert.That(itemAtTheStart).IsSameReferenceAs(expected: oldItem);
                await Assert.That(box.SelectedItem).IsSameReferenceAs(expected: newItem);
                await Assert.That(model.Selected).IsSameReferenceAs(expected: newItem);
            });

    // Avalonia does not change what the box shows when the new item is equal to the old one. A view model that loads
    // its list again can change the text of the selected item and not its id, and the box must then show the new text.
    // The position of the item does not change, thus a binding of SelectedIndex must get nothing.
    [Test]
    [MatrixDataSource]
    public Task TheBoxShowsAnEqualItemOfANewList(
        [Matrix(ItemView.Text, ItemView.ItemTemplate, ItemView.RecyclingItemTemplate, ItemView.DisplayMember)]
        ItemView view,
        [Matrix(true, false)] bool setsTheSelectedItem,
        [Matrix(true, false)] bool isOpen) =>
        TestApplication.Run(
            test: async () =>
            {
                Person newItem = new(id: 2, name: "Robert");
                Person[] oldItems = [new(id: 1, name: "Ann"), new(id: 2, name: "Bob")];
                Person[] newItems = [new(id: 1, name: "Ann"), newItem];
                ComboBox box = new() { ItemsSource = oldItems, SelectedItem = oldItems[1] };
                SetItemView(box: box, view: view);
                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();
                box.IsDropDownOpen = isOpen;
                window.UpdateLayout();
                string? textAtTheStart = ShownText(box: box);
                List<int> indexes = [];

                box.PropertyChanged +=
                    (_, change) =>
                    {
                        if (change.Property == SelectingItemsControl.SelectedIndexProperty)
                        {
                            indexes.Add(item: change.GetNewValue<int>());
                        }
                    };

                box.ItemsSource = newItems;

                if (setsTheSelectedItem)
                {
                    box.SelectedItem = newItem;
                }

                Shown.Settle();
                window.UpdateLayout();
                string? textAfterTheList = ShownText(box: box);
                window.Close();

                await Assert.That(textAtTheStart).IsEqualTo(expected: "Bob");
                await Assert.That(box.SelectedItem).IsSameReferenceAs(expected: newItem);
                await Assert.That(textAfterTheList).IsEqualTo(expected: "Robert");
                await Assert.That(indexes).IsEmpty();
            });

    // The selection goes from an item to an equal one of the same list, with no step between.
    [Test]
    [Arguments("Index")]
    [Arguments("Value")]
    public Task TheBoxShowsAnEqualItemOfTheSameList(string path) =>
        TestApplication.Run(
            test: async () =>
            {
                Person[] items = [new(id: 1, name: "Ann"), new(id: 2, name: "Bob"), new(id: 2, name: "Robert")];
                AnnouncingModel model = new() { Items = items, Index = 1, Value = items[1] };
                ComboBox box = new() { DataContext = model };

                box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

                box.Bind(
                    property: path == "Index"
                        ? SelectingItemsControl.SelectedIndexProperty
                        : SelectingItemsControl.SelectedValueProperty,
                    binding: new ReflectionBinding(path: path) { Mode = BindingMode.TwoWay });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();
                window.UpdateLayout();
                string? textAtTheStart = ShownText(box: box);

                box.SelectedIndex = 2;
                Shown.Settle();
                window.UpdateLayout();
                string? textAfterTheSelection = ShownText(box: box);
                window.Close();

                await Assert.That(textAtTheStart).IsEqualTo(expected: "Bob");
                await Assert.That(box.SelectedItem).IsSameReferenceAs(expected: items[2]);
                await Assert.That(textAfterTheSelection).IsEqualTo(expected: "Robert");
            });

    // The binding of the list comes before the one of the item. The record of the base must have the first item.
    [Test]
    public Task ANewListKeepsTheItemWhenTheValueIsBoundBeforeTheListAndTheItem() =>
        TestApplication.Run(
            test: static async () =>
            {
                AnnouncingModel model = new() { Items = ["A", "B"], Item = "B", Value = "B" };
                ComboBox box = new() { DataContext = model };

                box.Bind(
                    property: SelectingItemsControl.SelectedValueProperty,
                    binding: new ReflectionBinding(path: "Value") { Mode = BindingMode.TwoWay });

                box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

                box.Bind(
                    property: ComboBox.SelectedItemProperty,
                    binding: new ReflectionBinding(path: "Item") { Mode = BindingMode.TwoWay });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();

                object? itemAtTheStart = box.SelectedItem;

                PostTogether(() => model.Items = ["C", "B"]);
                Shown.Settle();
                window.Close();

                await Assert.That(itemAtTheStart).IsEqualTo(expected: "B");
                await Assert.That(box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(model.Item).IsEqualTo(expected: "B");
                await Assert.That(model.Value).IsEqualTo(expected: "B");
            });

    // Avalonia keeps its own record of the selected items, and an item of an earlier list can stay in it. A
    // later list that has the item again then selects it, although the view model has no selected item.
    [Test]
    public Task AnItemOfAnEarlierListIsNotSelectedAgainWhenTheViewModelHasNoSelectedItem() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["C"], selected: "C");
                using Shown shown = Shown.InCode(model: model);

                model.Post(Change.Items("D"), Change.Selected(value: "D"));
                Shown.Settle();
                model.Post(Change.Items("C", "D"), Change.Selected(value: "C"));
                Shown.Settle();
                model.Post(Change.Items("D", "C"), Change.Selected(value: null));
                Shown.Settle();
                model.Post(Change.Items("B", "D"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsNull();
            });

    [Test]
    public Task AnIndexOfMinusOneThatArrivesWithAListSelectsNothing() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);
                string[] newItems = ["D", "B"];

                shown.Box.ItemsSource = newItems;
                shown.Box.SelectedIndex = -1;
                Shown.Settle();

                await Assert.That(shown.Box.SelectedItem).IsNull();
                await Assert.That(model.Selected).IsNull();
            });

    // The view model selects no item on purpose. An index that code set before that does not come back.
    [Test]
    [Arguments(new[] { "A", "B" }, true)]
    [Arguments(new[] { "C", "B" }, true)]
    [Arguments(new[] { "C", "B" }, false)]
    [Arguments(new[] { "C", "D" }, true)]
    public Task ANullOfTheViewModelSelectsNothingAfterCodeSetTheIndex(string[] newItems, bool listFirst) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "A");
                using Shown shown = Shown.InCode(model: model);
                shown.Box.SelectedIndex = 1;
                Shown.Settle();
                string? selectedByTheIndex = model.Selected;
                model.Writes.Clear();

                Change items = Change.Items(newItems);
                Change selected = Change.Selected(value: null);
                model.Post(listFirst ? [items, selected] : [selected, items]);
                Shown.Settle();

                await Assert.That(selectedByTheIndex).IsEqualTo(expected: "B");
                await Assert.That(shown.Box.SelectedIndex).IsEqualTo(expected: -1);
                await Assert.That(model.Writes).IsEmpty();
            });

    // The view model gives the same number again, for a different item.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task TheSameIndexAfterANewListSelectsItsItem(bool isTogether) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "A");
                SelectionModel indexModel = new(items: [], selected: "1");
                ComboBox box = new();

                box.Bind(
                    property: ItemsControl.ItemsSourceProperty,
                    binding: new ReflectionBinding(path: "Items") { Source = model });

                box.Bind(
                    property: SelectingItemsControl.SelectedIndexProperty,
                    binding: new ReflectionBinding(path: "Selected")
                    {
                        Source = indexModel,
                        Mode = BindingMode.TwoWay
                    });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();

                Action[] changes =
                    [() => model.SetItems(items: ["C", "D"]), () => indexModel.SetSelected(value: "1")];

                if (isTogether)
                {
                    PostTogether(changes: changes);
                }
                else
                {
                    foreach (Action change in changes)
                    {
                        PostTogether(change);
                        Shown.Settle();
                    }
                }

                Shown.Settle();
                window.Close();

                await Assert.That(box.SelectedItem).IsEqualTo(expected: "D");
                await Assert.That(box.SelectedIndex).IsEqualTo(expected: 1);
                await Assert.That(indexModel.Selected).IsEqualTo(expected: "1");
            });

    // A row can be null, and the user can select it. The selected item is then null, and the index is not -1. The null row
    // of the new list is at another index, and the item that was selected first is there too.
    [Test]
    [Arguments("Index")]
    [Arguments("Value")]
    public Task ANullRowThatTheUserSelectedStaysSelectedInANewListThatHasOne(string path) =>
        TestApplication.Run(
            test: async () =>
            {
                AnnouncingModel model = new() { Index = 1, Value = "A" };
                ComboBox box = new() { DataContext = model, ItemsSource = new[] { null, "A", "B" } };

                box.Bind(
                    property: path == "Index"
                        ? SelectingItemsControl.SelectedIndexProperty
                        : SelectingItemsControl.SelectedValueProperty,
                    binding: new ReflectionBinding(path: path) { Mode = BindingMode.TwoWay });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();

                object? itemAtTheStart = box.SelectedItem;

                box.SelectedIndex = 0;
                Shown.Settle();

                int indexOfTheUser = box.SelectedIndex;

                box.ItemsSource = new[] { "A", "C", null };
                Shown.Settle();
                window.Close();

                await Assert.That(itemAtTheStart).IsEqualTo(expected: "A");
                await Assert.That(indexOfTheUser).IsEqualTo(expected: 0);
                await Assert.That(box.SelectedItem).IsNull();
                await Assert.That(box.SelectedIndex).IsEqualTo(expected: 2);
            });

    // The index waits for the first list. The list of such a combo box starts no batch.
    [Test]
    public Task AnIndexThatIsBoundBeforeTheListComesSelectsItsItem() =>
        TestApplication.Run(
            test: static async () =>
            {
                AnnouncingModel indexModel = new() { Index = 1 };
                string[] firstItems = ["A", "B"];
                string[] nextItems = ["C", "B"];
                ComboBox box = new();

                box.Bind(
                    property: SelectingItemsControl.SelectedIndexProperty,
                    binding: new ReflectionBinding(path: "Index") { Source = indexModel, Mode = BindingMode.TwoWay });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();

                box.ItemsSource = firstItems;
                Shown.Settle();

                object? itemOfTheFirstList = box.SelectedItem;

                box.ItemsSource = nextItems;
                Shown.Settle();
                window.Close();

                await Assert.That(itemOfTheFirstList).IsEqualTo(expected: "B");
                await Assert.That(box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(indexModel.Index).IsEqualTo(expected: 1);
            });

    // XAML can set the index as a value, and the list comes later, with the data context.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task AnIndexThatIsSetBeforeTheListSelectsItsItem(bool isInXaml) =>
        TestApplication.Run(
            test: async () =>
            {
                ComboBox box = new();

                // XAML sets the properties of a control between these two calls.
                if (isInXaml)
                {
                    box.BeginInit();
                }

                box.SelectedIndex = 1;
                box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

                if (isInXaml)
                {
                    box.EndInit();
                }

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();
                box.DataContext = new SelectionModel(items: ["A", "B"], selected: "A");
                Shown.Settle();
                window.Close();

                await Assert.That(box.SelectedIndex).IsEqualTo(expected: 1);
                await Assert.That(box.SelectedItem).IsEqualTo(expected: "B");
            });

    [Test]
    public Task AnErrorOfTheBindingShowsOnTheControl() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);

                // The property is not a Maybe, thus the converter gives an error.
                shown.Box.Bind(
                    property: ComboBox.SelectedItemProperty,
                    binding: new ReflectionBinding(path: "Selected") { Converter = StringMaybeConverter.Instance });

                Shown.Settle();

                await Assert.That(DataValidationErrors.GetHasErrors(control: shown.Box)).IsTrue();
            });

    [Test]
    public Task AStyleCanSelectAndSetTheProperty() =>
        TestApplication.Run(
            test: static async () =>
            {
                string[] items = ["A", "B"];
                ComboBox box = new() { ItemsSource = items };

                box.Styles.Add(
                    item: new Style(selector: static style => style.OfType<global::Avalonia.Controls.ComboBox>())
                    {
                        Setters = { new Setter(property: ComboBox.SelectedItemProperty, value: "B") }
                    });

                box.Styles.Add(
                    item: new Style(
                        selector: static style =>
                            style.OfType<global::Avalonia.Controls.ComboBox>()
                                .PropertyEquals(property: ComboBox.SelectedItemProperty, value: "A"))
                    {
                        Setters = { new Setter(property: Control.TagProperty, value: "A is selected") }
                    });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();
                object? itemAtTheStart = box.SelectedItem;
                object? tagAtTheStart = box.Tag;
                box.SelectedIndex = 0;
                Shown.Settle();
                object? tagAfterTheChange = box.Tag;
                window.Close();

                await Assert.That(itemAtTheStart).IsEqualTo(expected: "B");
                await Assert.That(tagAtTheStart).IsNull();
                await Assert.That(tagAfterTheChange).IsEqualTo(expected: "A is selected");
            });

    [Test]
    [Arguments(BindingMode.OneWay, 0)]
    [Arguments(BindingMode.OneWayToSource, 1)]
    public Task ABindingInOneDirectionWritesOnlyInThatDirection(BindingMode mode, int writes) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model, mode: mode);

                shown.Box.SelectedIndex = 0;
                Shown.Settle();

                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "A");
                await Assert.That(model.Writes).Count().IsEqualTo(expected: writes);
            });

    // A handler of SelectionChanged often reads the view model.
    [Test]
    public Task TheViewModelHasTheItemOfTheUserWhenSelectionChangedRuns() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);
                List<string> selectedAtTheEvent = [];
                shown.Box.SelectionChanged += (_, _) => selectedAtTheEvent.Add(item: model.Selected ?? "null");

                shown.Box.SelectedIndex = 0;

                await Assert.That(selectedAtTheEvent)
                    .IsEquivalentTo(expected: ["A"], ordering: CollectionOrdering.Matching);
            });

    // Only the user and a selected item that the list does not have write to the view model. The seeds are
    // fixed, thus a failure comes again.
    [Test]
    public Task RandomChangesOfTheViewModelWriteNothing() =>
        TestApplication.Run(
            test: static async () =>
            {
                List<string> failures = [];

                for (int seed = 0; seed < 100; seed++)
                {
                    Random random = new(Seed: seed);
                    SelectionModel model = new(items: ["A", "B"], selected: "B");
                    using Shown shown = Shown.InCode(model: model);

                    for (int step = 0; step < 12; step++)
                    {
                        string[] list = [.. AllItems.Where(predicate: _ => random.Next(maxValue: 2) == 0)];

                        string? selected =
                            list.Length == 0 || random.Next(maxValue: 5) == 0
                                ? null
                                : list[random.Next(maxValue: list.Length)];

                        Change items = Change.Items(items: list);
                        Change item = Change.Selected(value: selected);
                        model.Post(random.Next(maxValue: 2) == 0 ? [items, item] : [item, items]);
                        Shown.Settle();

                        if (model.Writes.Count > 0 || !Equals(objA: shown.Box.SelectedItem, objB: selected))
                        {
                            string writes = string.Join(separator: ", ", values: model.Writes);
                            failures.Add(item: $"seed {seed}, step {step}: {writes}");

                            break;
                        }
                    }
                }

                await Assert.That(failures).IsEmpty();
            });

    // Window.Show runs the first layout before the dispatcher runs its next work. A window that takes the
    // size of its content uses that layout for its size and its place.
    [Test]
    public Task AWindowThatTheControlFillsHasItsSizeWhenItOpens() =>
        TestApplication.Run(
            test: static async () =>
            {
                (Size opened, Size settled) = OpenAWindowAround(isUsual: false);
                (Size usual, _) = OpenAWindowAround(isUsual: true);

                await Assert.That(opened).IsEqualTo(expected: usual);
                await Assert.That(settled).IsEqualTo(expected: usual);
            });

    // A panel makes a container until the containers fill the screen. A row with no height gets it to make
    // one for each item.
    [Test]
    public Task ARowOfAListHasItsHeightInTheLayoutThatMakesIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                IReadOnlyList<object?> rows =
                [
                    .. Enumerable.Range(start: 0, count: 200)
                        .Select(selector: static _ => new SelectionModel(items: ["A", "B"], selected: "B"))
                ];

                GivenRowsModel source = new();
                source.Give(value: new VirtualRows(TotalCount: rows.Count, Offset: 0, Items: rows));

                VirtualizingItemsControl list = new()
                {
                    ItemTemplate =
                        new FuncDataTemplate<SelectionModel>(
                            build: static (_, _) => Shown.Bound(mode: BindingMode.TwoWay),
                            supportsRecycling: true),
                    Source = source
                };

                Window window = new() { Content = list, Width = 300, Height = 200 };
                window.Show();
                int containersAtTheStart = list.GetRealizedContainers().Count();
                Shown.Settle();
                window.UpdateLayout();
                int firstPosition = list.GetRealizedContainers().Min(selector: list.IndexFromContainer);
                window.Close();

                await Assert.That(containersAtTheStart).IsLessThan(maximum: 20);
                await Assert.That(firstPosition).IsEqualTo(expected: 0);
            });

    // A panel that uses its rows again gives a row the next view model in its measure. The combo box of the row
    // keeps its size and its place in the tree, thus only the batch can ask for the measure.
    [Test]
    public Task AViewModelThatALayoutGivesShowsInThatLayout() =>
        TestApplication.Run(
            test: static async () =>
            {
                ComboBox box = Shown.Bound(mode: BindingMode.TwoWay);

                ModelInMeasure row = new()
                {
                    Child = box,
                    Next = new SelectionModel(items: ["A", "B"], selected: "B")
                };

                Window window = new() { Content = row, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();

                SelectionModel next = new(items: ["C", "D"], selected: "D");
                row.Next = next;
                row.InvalidateMeasure();
                window.UpdateLayout();
                object? shownItem = box.SelectionBoxItem;
                window.Close();

                await Assert.That(shownItem).IsEqualTo(expected: "D");
                await Assert.That(next.Writes).IsEmpty();
            });

    // With an open list, the end of a batch scrolls to the new item. That scroll runs a layout, which measures
    // the control while the batch ends.
    [Test]
    public Task ABatchEndsWhileTheListIsOpen() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);
                shown.Box.IsDropDownOpen = true;
                shown.Layout();

                model.Post(Change.Items("C", "D"), Change.Selected(value: "D"));
                Shown.Settle();
                shown.Layout();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "D");
            });

    // Avalonia writes null and then the value again when it applies a list. Thus, these tests look at the value
    // that the view model has at the end.
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public Task AComboBoxThatSelectsByValueKeepsTheValueOfTheViewModel(
        bool hasValueBinding,
        bool isDataContextFirst) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");

                using Shown shown =
                    Shown.ByValue(
                        model: model,
                        hasValueBinding: hasValueBinding,
                        isDataContextFirst: isDataContextFirst);

                string? valueAtTheStart = model.Selected;
                object? itemAtTheStart = shown.Box.SelectedItem;
                model.Post(Change.Items("C", "B"));
                Shown.Settle();
                string? valueAfterTheList = model.Selected;
                model.Post(Change.Selected(value: "C"));
                Shown.Settle();

                await Assert.That(valueAtTheStart).IsEqualTo(expected: "B");
                await Assert.That(itemAtTheStart).IsEqualTo(expected: "B");
                await Assert.That(valueAfterTheList).IsEqualTo(expected: "B");
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "C");
                await Assert.That(shown.Box.SelectedValue).IsEqualTo(expected: "C");
            });

    // The binding of SelectedItem gives the value back while Avalonia changes its selection. A batch that starts at
    // that time and ends when SelectedValue changes stops the change of the list, and the view model loses its item.
    [Test]
    [Arguments(BindingMode.TwoWay)]
    [Arguments(BindingMode.OneWayToSource)]
    public Task AListThatStillHasTheItemKeepsItWhenTheItemAndTheValueAreBound(BindingMode valueMode) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                SelectionModel valueModel = new(items: [], selected: "B");
                using Shown shown = Shown.InCode(model: model);

                shown.Box.Bind(
                    property: SelectingItemsControl.SelectedValueProperty,
                    binding: new ReflectionBinding(path: "Selected") { Source = valueModel, Mode = valueMode });

                Shown.Settle();
                model.Post(Change.Items("C", "B"));
                Shown.Settle();

                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(shown.Box.ItemCount).IsEqualTo(expected: 2);
                await Assert.That(model.Selected).IsEqualTo(expected: "B");
                await Assert.That(valueModel.Selected).IsEqualTo(expected: "B");
            });

    // The item waits for its list also when SelectedValue has a binding.
    [Test]
    [Arguments(BindingMode.TwoWay, true)]
    [Arguments(BindingMode.TwoWay, false)]
    [Arguments(BindingMode.OneWayToSource, true)]
    [Arguments(BindingMode.OneWayToSource, false)]
    public Task AnItemBeforeItsListIsKeptWhenTheItemAndTheValueAreBound(BindingMode valueMode, bool isListEmpty) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: isListEmpty ? [] : ["A"], selected: "A");
                SelectionModel valueModel = new(items: [], selected: "A");
                using Shown shown = ShownWithValue(model: model, valueModel: valueModel, valueMode: valueMode);

                model.Post(Change.Selected(value: "B"), Change.Items("C", "B"));
                Shown.Settle();

                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(model.Selected).IsEqualTo(expected: "B");
                await Assert.That(valueModel.Selected).IsEqualTo(expected: "B");
            });

    // The value must not end the wait of the item.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task AnItemAndAValueBeforeTheirListAreKept(bool isItemFirst) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["A"], selected: "A");
                SelectionModel valueModel = new(items: [], selected: "A");

                using Shown shown =
                    ShownWithValue(model: model, valueModel: valueModel, valueMode: BindingMode.TwoWay);

                PostTogether(
                    isItemFirst
                        ? () => model.SetSelected(value: "B")
                        : () => valueModel.SetSelected(value: "B"),
                    isItemFirst
                        ? () => valueModel.SetSelected(value: "B")
                        : () => model.SetSelected(value: "B"),
                    () => model.SetItems(items: ["C", "B"]));

                Shown.Settle();

                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
                await Assert.That(shown.Box.SelectedValue).IsEqualTo(expected: "B");
                await Assert.That(model.Selected).IsEqualTo(expected: "B");
                await Assert.That(valueModel.Selected).IsEqualTo(expected: "B");
            });

    // The base keeps a record of the items that it selected. After the first change, that record has both items. That
    // needs a view model that also announces the values that the view writes, and an old item at another index.
    [Test]
    public Task AnItemThatWasSelectedEarlierIsNotSelectedAgainWhenTheItemAndTheValueAreBound() =>
        TestApplication.Run(
            test: static async () =>
            {
                AnnouncingModel model = new() { Items = ["A", "B"], Item = "B", Value = "B" };
                ComboBox box = new() { DataContext = model };

                box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

                box.Bind(
                    property: ComboBox.SelectedItemProperty,
                    binding: new ReflectionBinding(path: "Item") { Mode = BindingMode.TwoWay });

                box.Bind(
                    property: SelectingItemsControl.SelectedValueProperty,
                    binding: new ReflectionBinding(path: "Value") { Mode = BindingMode.TwoWay });

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();

                PostTogether(
                    () => model.Item = "C",
                    () => model.Value = "C",
                    () => model.Items = ["C", "D", "B"]);

                Shown.Settle();

                object? itemBefore = box.SelectedItem;

                PostTogether(() => model.Items = ["A", "B"]);
                Shown.Settle();
                window.Close();

                await Assert.That(itemBefore).IsEqualTo(expected: "C");
                await Assert.That(box.SelectedItem).IsNull();
                await Assert.That(model.Item).IsNull();
                await Assert.That(model.Value).IsNull();
            });

    // Code sets the item, and no binding of SelectedValue is there. The item then waits for its list.
    [Test]
    public Task AnItemThatCodeSetsBeforeItsListIsKeptWithASelectedValueBinding() =>
        TestApplication.Run(
            test: static async () =>
            {
                string[] items = ["A", "B"];
                string[] newItems = ["C", "D"];

                ComboBox box = new()
                {
                    SelectedValueBinding = new ReflectionBinding(path: "."), ItemsSource = items, SelectedItem = "B"
                };

                Window window = new() { Content = box, Width = 300, Height = 200 };
                window.Show();
                Shown.Settle();
                box.SelectedItem = "D";
                box.ItemsSource = newItems;
                Shown.Settle();
                window.Close();

                await Assert.That(box.SelectedItem).IsEqualTo(expected: "D");
            });

    [Test]
    public Task AComboBoxThatSelectsByItemBatchesAlsoWithASelectedValueBinding() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);
                shown.Box.SelectedValueBinding = new ReflectionBinding(path: ".");
                Shown.Settle();

                model.Post(Change.Items("C", "D"), Change.Selected(value: "D"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "D");
                await Assert.That(shown.Box.SelectedValue).IsEqualTo(expected: "D");
            });

    // The base clears SelectedValue when it applies the list, and the selected item does not change here. Each item
    // has the same value, thus a selection by the value selects the first item, which is the wrong one.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task ANewListThatStillHasTheSelectedItemKeepsTheSelectedValue(bool hasValueBinding) =>
        TestApplication.Run(
            test: async () =>
            {
                SelectionModel model = new(items: ["AA", "BB"], selected: "BB");
                using Shown shown = Shown.InCode(model: model);

                if (hasValueBinding)
                {
                    shown.Box.SelectedValueBinding = new ReflectionBinding(path: "Length");
                }

                Shown.Settle();
                object? before = shown.Box.SelectedValue;

                model.Post(Change.Items("CC", "BB"));
                Shown.Settle();

                await Assert.That(before).IsEqualTo(expected: hasValueBinding ? 2 : "BB");
                await Assert.That(shown.Box.SelectedValue).IsEqualTo(expected: before);
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "BB");
                await Assert.That(shown.Box.SelectedIndex).IsEqualTo(expected: 1);
                await Assert.That(model.Writes).IsEmpty();
            });

    [Test]
    public Task ANewListWithoutTheSelectedItemClearsTheSelectedValue() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["AA", "BB"], selected: "BB");
                using Shown shown = Shown.InCode(model: model);
                shown.Box.SelectedValueBinding = new ReflectionBinding(path: "Length");
                Shown.Settle();

                model.Post(Change.Items("CC", "DD"));
                Shown.Settle();

                await Assert.That(shown.Box.SelectedItem).IsNull();
                await Assert.That(shown.Box.SelectedValue).IsNull();
            });

    [Test]
    public Task ABindingInXamlBatches() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.InXaml(model: model);

                model.Post(Change.Selected(value: "B"), Change.Items("None", "A", "B"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
            });

    [Test]
    public Task ANewListThatHasTheSelectedItemKeepsItAndWritesNothing() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None", "A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);

                model.Post(Change.Items("None", "B", "A"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
            });

    [Test]
    public Task AListAndThenItsSelectedItemInTwoItemsApplyWithNoWrite() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.InCode(model: model);

                model.Post(Change.Items("None", "A", "B"));
                Shown.Settle();
                model.Post(Change.Selected(value: "B"));
                Shown.Settle();

                await Assert.That(model.Writes).IsEmpty();
                await Assert.That(shown.Box.SelectedItem).IsEqualTo(expected: "B");
            });

    // A usual combo box does the same.
    [Test]
    public Task ASelectedItemThatTheListDoesNotHaveSelectsNothingAndWritesNull() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None", "A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);

                model.Post(Change.Selected(value: "Z"));
                Shown.Settle();

                await Assert.That(model.Writes)
                    .IsEquivalentTo(expected: ["null"], ordering: CollectionOrdering.Matching);

                await Assert.That(shown.Box.SelectedItem).IsNull();
                await Assert.That(model.Selected).IsNull();
            });

    [Test]
    public Task ASelectionOfTheUserGoesToTheViewModel() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None", "A", "B"], selected: "B");
                using Shown shown = Shown.InCode(model: model);

                shown.Box.SelectedIndex = 1;
                Shown.Settle();
                shown.Box.SelectedIndex = 0;
                Shown.Settle();

                await Assert.That(model.Writes)
                    .IsEquivalentTo(expected: ["A", "None"], ordering: CollectionOrdering.Matching);

                await Assert.That(model.Selected).IsEqualTo(expected: "None");
            });

    [Test]
    public Task TheControlHasTheTemplateOfAComboBox() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.InCode(model: model);

                await Assert.That(shown.Box.Template).IsNotNull();
            });

    // This is the behavior that the ComboBox of this package prevents. If an update of Avalonia changes it, this
    // test fails and tells you to look at the control again.
    [Test]
    public Task AUsualComboBoxLosesASelectedItemThatArrivesBeforeItsList() =>
        TestApplication.Run(
            test: static async () =>
            {
                SelectionModel model = new(items: ["None"], selected: "None");
                using Shown shown = Shown.Usual(model: model);

                model.Post(Change.Selected(value: "B"), Change.Items("None", "A", "B"));
                Shown.Settle();

                await Assert.That(model.Writes)
                    .IsEquivalentTo(expected: ["null"], ordering: CollectionOrdering.Matching);

                await Assert.That(shown.Box.SelectedItem).IsNull();
            });

    private static (Size Opened, Size Settled) OpenAWindowAround(bool isUsual)
    {
        SelectionModel model = new(items: ["A long name of an item", "B"], selected: "A long name of an item");

        Window window = new()
        {
            SizeToContent = SizeToContent.WidthAndHeight,
            ContentTemplate =
                new FuncDataTemplate<SelectionModel>(
                    build: (_, _) => isUsual ? Shown.UsualBound() : Shown.Bound(mode: BindingMode.TwoWay)),
            Content = model
        };

        window.Show();
        Size opened = window.ClientSize;
        Shown.Settle();
        window.UpdateLayout();
        Size settled = window.ClientSize;
        window.Close();

        return (Opened: opened, Settled: settled);
    }

    // The text that the closed box draws.
    private static string? ShownText(Visual box) =>
        box.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(predicate: static text => text.IsVisible)?.Text;

    private static void SetItemView(ItemsControl box, ItemView view)
    {
        switch (view)
        {
            case ItemView.ItemTemplate or ItemView.RecyclingItemTemplate:
                box.ItemTemplate = new FuncDataTemplate<Person>(
                    build: static (_, _) =>
                        new TextBlock
                        {
                            [!TextBlock.TextProperty] = new ReflectionBinding(path: nameof(Person.Name))
                        },
                    supportsRecycling: view == ItemView.RecyclingItemTemplate);

                break;
            case ItemView.DisplayMember:
                box.DisplayMemberBinding = new ReflectionBinding(path: nameof(Person.Name));

                break;
        }
    }

    // How the box shows an item. A template that supports recycling keeps its view and gives it the new item.
    public enum ItemView
    {
        Text,
        ItemTemplate,
        RecyclingItemTemplate,
        DisplayMember
    }

    // Two persons with one id are equal, also when their names are different.
    private sealed class Person(in int id, in string name)
    {
        private readonly int id = id;

        public string Name { get; } = name;

        public override bool Equals(object? obj) => obj is Person other && other.id == this.id;

        public override int GetHashCode() => this.id;

        public override string ToString() => this.Name;
    }

    private static Shown ShownWithValue(SelectionModel model, SelectionModel valueModel, BindingMode valueMode)
    {
        Shown shown = Shown.InCode(model: model);

        shown.Box.Bind(
            property: SelectingItemsControl.SelectedValueProperty,
            binding: new ReflectionBinding(path: "Selected") { Source = valueModel, Mode = valueMode });

        Shown.Settle();

        return shown;
    }

    // Makes changes of two models in one item of the dispatcher.
    private static void PostTogether(params IReadOnlyList<Action> changes) =>
        Dispatcher.UIThread.Post(
            action: () =>
            {
                foreach (Action change in changes)
                {
                    change();
                }
            });

    // ReSharper disable once InheritdocConsiderUsage - A nested model of the tests has no documentation.
    private sealed class AnnouncingModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public IReadOnlyList<object> Items
        {
            get;
            set
            {
                field = value;
                this.Announce(property: nameof(this.Items));
            }
        } = [];

        public object? Item
        {
            get;
            set
            {
                field = value;
                this.Announce(property: nameof(this.Item));
            }
        }

        public object? Value
        {
            get;
            set
            {
                field = value;
                this.Announce(property: nameof(this.Value));
            }
        }

        public int Index
        {
            get;
            init
            {
                field = value;
                this.Announce(property: nameof(this.Index));
            }
        }

        private void Announce(string property) =>
            this.PropertyChanged?.Invoke(sender: this, e: new PropertyChangedEventArgs(propertyName: property));
    }

    private sealed class VersionModel
    {
        public Version? Selected { get; set; }
    }

    private sealed class ModelInMeasure : Decorator
    {
        public SelectionModel? Next { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (this.Child is { } child)
            {
                child.DataContext = this.Next;
            }

            return base.MeasureOverride(availableSize: availableSize);
        }
    }

    // A combo box in a window. It binds to a model and has the first values of the model.
    private sealed class Shown : IDisposable
    {
        private readonly Window window;

        private Shown(global::Avalonia.Controls.ComboBox box, SelectionModel model, Control? content = null)
        {
            this.Box = box;
            this.window = new Window { Content = content ?? box, Width = 300, Height = 200 };
            this.window.Show();
            Settle();
            model.Writes.Clear();
        }

        public global::Avalonia.Controls.ComboBox Box { get; }

        public static Shown InCode(SelectionModel model, BindingMode mode = BindingMode.TwoWay)
        {
            ComboBox box = Bound(mode: mode);
            box.DataContext = model;

            return new Shown(box: box, model: model);
        }

        public static ComboBox Bound(BindingMode mode)
        {
            ComboBox box = new();
            box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

            box.Bind(
                property: ComboBox.SelectedItemProperty,
                binding: new ReflectionBinding(path: "Selected") { Mode = mode });

            return box;
        }

        public static Shown ByValue(SelectionModel model, bool hasValueBinding, bool isDataContextFirst)
        {
            ComboBox box = new();

            if (isDataContextFirst)
            {
                box.DataContext = model;
            }

            // XAML sets the properties of a control between these two calls.
            box.BeginInit();
            box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

            if (hasValueBinding)
            {
                box.SelectedValueBinding = new ReflectionBinding(path: ".");
            }

            box.Bind(
                property: SelectingItemsControl.SelectedValueProperty,
                binding: new ReflectionBinding(path: "Selected") { Mode = BindingMode.TwoWay });

            box.EndInit();
            box.DataContext = model;

            return new Shown(box: box, model: model);
        }

        public static Shown InCodeThroughTheBase(SelectionModel model)
        {
            ComboBox box = new() { DataContext = model };
            box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

            box.Bind(
                property: SelectingItemsControl.SelectedItemProperty,
                binding: new ReflectionBinding(path: "Selected") { Mode = BindingMode.TwoWay });

            return new Shown(box: box, model: model);
        }

        public static Shown InXaml(SelectionModel model)
        {
            ComboBoxView view = new() { DataContext = model };

            return new Shown(box: view.Box, model: model, content: view);
        }

        public static Shown Usual(SelectionModel model)
        {
            global::Avalonia.Controls.ComboBox box = UsualBound();
            box.DataContext = model;

            return new Shown(box: box, model: model);
        }

        public static global::Avalonia.Controls.ComboBox UsualBound()
        {
            global::Avalonia.Controls.ComboBox box = new();
            box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

            box.Bind(
                property: SelectingItemsControl.SelectedItemProperty,
                binding: new ReflectionBinding(path: "Selected") { Mode = BindingMode.TwoWay });

            return box;
        }

        // Runs the work of the dispatcher, which includes the posted changes and the end of a batch.
        public static void Settle() => Dispatcher.UIThread.RunJobs();

        public void Layout() => this.window.UpdateLayout();

        public void Dispose() => this.window.Close();
    }
}
