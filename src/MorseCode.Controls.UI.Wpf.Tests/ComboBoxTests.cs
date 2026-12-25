using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks that a <see cref="ComboBox" /> applies a new list and a new selected
///     item together, and writes nothing back while it applies them.
/// </summary>
public sealed class ComboBoxTests
{
    private const string StyleMark = "style of the application";

    private static readonly string[] ThreeItems = ["A", "B", "C"];

    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task AListAndItsSelectedItemInOneItemApplyTogether(bool listFirst, bool hasOldItem)
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));
        IReadOnlyList<string> changes = await shown.RecordSelectionChanges();
        string[] items = hasOldItem ? ["C", "A", "D"] : ["C", "D"];

        await shown.Turn(action: (_, model) => model.SetBoth(items: items, selected: "D", listFirst: listFirst));

        await Assert.That(shown.Model.Writes).IsEmpty();
        await Assert.That(changes).IsEquivalentTo(expected: ["-A +D"], ordering: CollectionOrdering.Matching);
        await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsEqualTo(expected: "D");
        await Assert.That(await shown.Read(read: static box => box.Items.Count)).IsEqualTo(expected: items.Length);
    }

    // This is why the control is there. When WPF changes this, the control is not necessary.
    [Test]
    public async Task TheComboBoxOfWpfWritesANullThatTheViewModelDidNotChoose()
    {
        using ShownComboBox<System.Windows.Controls.ComboBox> shown =
            new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        await shown.Turn(
            action: static (_, model) => model.SetBoth(items: ["C", "D"], selected: "D", listFirst: true));

        await Assert.That(shown.Model.Writes)
            .IsEquivalentTo(expected: ["null"], ordering: CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AListWithNoSelectedItemWritesNothing(bool listFirst)
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        await shown.Turn(action: (_, model) => model.SetBoth(items: ["C"], selected: null, listFirst: listFirst));

        await Assert.That(shown.Model.Writes).IsEmpty();
        await Assert.That(await shown.Read(read: static box => box.SelectedIndex)).IsEqualTo(expected: -1);
    }

    [Test]
    public async Task ANewListThatHasTheSelectedItemKeepsItAndWritesNothing()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));
        IReadOnlyList<string> changes = await shown.RecordSelectionChanges();

        await shown.Turn(action: static (_, model) => model.SetItems("C", "A"));

        await Assert.That(shown.Model.Writes).IsEmpty();
        await Assert.That(changes).IsEmpty();
        await Assert.That(await shown.Read(read: static box => box.SelectedIndex)).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task ANewListWithoutTheSelectedItemSelectsNothingAndWritesNull()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        await shown.Turn(action: static (_, model) => model.SetItems("C"));

        await Assert.That(shown.Model.Writes)
            .IsEquivalentTo(expected: ["null"], ordering: CollectionOrdering.Matching);

        await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsNull();
    }

    [Test]
    public async Task ASelectedItemWaitsForAListThatHasIt()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        await shown.Turn(action: static (_, model) => model.SetSelected(value: "D"));
        object? before = await shown.Read(read: static box => box.SelectedItem);
        await shown.Turn(action: static (_, model) => model.SetItems("C", "D"));

        await Assert.That(before).IsEqualTo(expected: "A");
        await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsEqualTo(expected: "D");
        await Assert.That(shown.Model.Writes).IsEmpty();
    }

    [Test]
    public async Task ASelectionOfTheUserGoesToTheViewModel()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        await shown.Turn(action: static (box, _) => box.SelectedIndex = 1);

        await Assert.That(shown.Model.Writes).IsEquivalentTo(expected: ["B"], ordering: CollectionOrdering.Matching);
    }

    // Code of a view can read the list while the control holds the new one.
    [Test]
    public async Task TheOldListIsThereUntilTheEndOfTheItem()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));
        int during = 0;

        await shown.Turn(
            action: (box, model) =>
            {
                model.SetItems("A", "B", "C");
                during = box.Items.Count;
            });

        await Assert.That(during).IsEqualTo(expected: 2);
        await Assert.That(await shown.Read(read: static box => box.Items.Count)).IsEqualTo(expected: 3);
    }

    [Test]
    public async Task AMeasureInTheSameItemAppliesTheList()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));
        object? during = null;

        await shown.Turn(
            action: (box, model) =>
            {
                model.SetBoth(items: ["C", "D"], selected: "D", listFirst: true);
                box.Measure(availableSize: new Size(width: 200, height: 100));
                during = box.SelectedItem;
            });

        await Assert.That(during).IsEqualTo(expected: "D");
        await Assert.That(shown.Model.Writes).IsEmpty();
    }

    [Test]
    public async Task AHandlerThatChangesBothAgainGetsTheSecondChangeTogetherToo()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        await shown.Turn(
            action: static (box, model) =>
                box.SelectionChanged += (_, _) =>
                {
                    if (model.Selected == "D")
                    {
                        model.SetBoth(items: ["E", "F"], selected: "F", listFirst: true);
                    }
                });

        IReadOnlyList<string> changes = await shown.RecordSelectionChanges();

        await shown.Turn(
            action: static (_, model) => model.SetBoth(items: ["C", "D"], selected: "D", listFirst: true));

        await Assert.That(shown.Model.Writes).IsEmpty();
        await Assert.That(changes).IsEquivalentTo(expected: ["-A +D", "-D +F"], ordering: CollectionOrdering.Matching);
        await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsEqualTo(expected: "F");
    }

    [Test]
    public async Task RandomChangesOfTheViewModelWriteNothing()
    {
        string[] all = ["A", "B", "C", "D"];
        Random random = new(Seed: 38);
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: all, selected: "A"));

        for (int turn = 0; turn < 150; turn++)
        {
            string[] items = [.. all.Where(predicate: _ => random.Next(maxValue: 2) == 0)];

            string? selected =
                items.Length == 0 || random.Next(maxValue: 5) == 0
                    ? null
                    : items[random.Next(maxValue: items.Length)];

            bool listFirst = random.Next(maxValue: 2) == 0;

            await shown.Turn(
                action: (_, model) => model.SetBoth(items: items, selected: selected, listFirst: listFirst));

            await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsEqualTo(expected: selected);
            await Assert.That(shown.Model.Writes).IsEmpty();
        }
    }

    // A value of SelectedValue or an index is lost when the list comes after it. Thus, the list must not wait.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ABoxThatBindsAnotherPropertyOfTheSelectionAppliesTheListImmediately(bool byValue)
    {
        using ShownComboBox<ComboBox> shown =
            new(
                model: new SelectionModel(items: ["A", "B"], selected: byValue ? "A" : "0"),
                selection: byValue ? Selector.SelectedValueProperty : Selector.SelectedIndexProperty);

        await shown.Turn(
            action: (_, model) =>
                model.SetBoth(items: ["C", "D"], selected: byValue ? "D" : "1", listFirst: true));

        await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsEqualTo(expected: "D");
    }

    [Test]
    public async Task ABoxThatBindsTheItemAndTheValueAppliesTheListImmediately()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));
        int during = 0;

        await shown.Turn(
            action: (box, model) =>
            {
                box.SetBinding(
                    dp: Selector.SelectedValueProperty,
                    binding: new Binding(path: nameof(SelectionModel.Selected)));

                model.SetItems("A", "B", "C");
                during = box.Items.Count;
            });

        await Assert.That(during).IsEqualTo(expected: 3);
    }

    [Test]
    public async Task AListWithNoBindingAppliesImmediately()
    {
        using ShownComboBox<ComboBox> shown =
            new(
                model: new SelectionModel(items: [], selected: "A"),
                bind: static box => box.SetBinding(
                    dp: Selector.SelectedItemProperty,
                    binding: new Binding(path: nameof(SelectionModel.Selected))));

        int during = 0;

        await shown.Turn(
            action: (box, _) =>
            {
                box.ItemsSource = ThreeItems;
                during = box.Items.Count;
            });

        await Assert.That(during).IsEqualTo(expected: 3);
    }

    [Test]
    public async Task TheControlHasTheStyleOfTheApplicationForAComboBox()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        object? tag =
            await shown.Read(
                read: static box =>
                {
                    Style style = new(targetType: typeof(System.Windows.Controls.ComboBox));
                    style.Setters.Add(item: new Setter(property: FrameworkElement.TagProperty, value: StyleMark));
                    Grid parent = new() { Resources = { [key: typeof(System.Windows.Controls.ComboBox)] = style } };
                    parent.Children.Add(element: box);

                    return box.Tag;
                });

        await Assert.That(tag).IsEqualTo(expected: StyleMark);
    }

    [Test]
    public async Task TheControlHasTheTemplateOfTheThemeWithNoStyleOfTheApplication()
    {
        using ShownComboBox<ComboBox> shown = new(model: new SelectionModel(items: ["A", "B"], selected: "A"));

        double height =
            await shown.Read(
                read: static box =>
                {
                    box.Measure(availableSize: new Size(width: 200, height: 100));

                    return box.DesiredSize.Height;
                });

        await Assert.That(height).IsGreaterThan(minimum: 0.0);
    }

    [Test]
    public async Task ABindingInXamlAppliesBothTogether()
    {
        using ShownComboBox<BoundComboBox> shown =
            new(model: new SelectionModel(items: ["A", "B"], selected: "A"), bind: static _ => { });

        object? first = await shown.Read(read: static box => box.SelectedItem);

        await shown.Turn(
            action: static (_, model) => model.SetBoth(items: ["C", "D"], selected: "D", listFirst: true));

        await Assert.That(first).IsEqualTo(expected: "A");
        await Assert.That(await shown.Read(read: static box => box.SelectedItem)).IsEqualTo(expected: "D");
        await Assert.That(shown.Model.Writes).IsEmpty();
    }
}
