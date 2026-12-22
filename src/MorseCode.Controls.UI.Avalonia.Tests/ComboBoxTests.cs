using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Styling;
using Avalonia.Threading;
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
                            failures.Add(
                                item: $"seed {seed}, step {step}: {string.Join(separator: ", ", values: model.Writes)}");

                            break;
                        }
                    }
                }

                await Assert.That(failures).IsEmpty();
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
            ComboBox box = new() { DataContext = model };
            box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

            box.Bind(
                property: ComboBox.SelectedItemProperty,
                binding: new ReflectionBinding(path: "Selected") { Mode = mode });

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
            global::Avalonia.Controls.ComboBox box = new() { DataContext = model };
            box.Bind(property: ItemsControl.ItemsSourceProperty, binding: new ReflectionBinding(path: "Items"));

            box.Bind(
                property: SelectingItemsControl.SelectedItemProperty,
                binding: new ReflectionBinding(path: "Selected") { Mode = BindingMode.TwoWay });

            return new Shown(box: box, model: model);
        }

        // Runs the work of the dispatcher, which includes the posted changes and the end of a batch.
        public static void Settle() => Dispatcher.UIThread.RunJobs();

        public void Dispose() => this.window.Close();
    }
}
