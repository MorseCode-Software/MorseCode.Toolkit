using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks that <see cref="MaybeConverter{T,TSelf}" />, closed by
///     <see cref="StringMaybeConverter" />, converts a <see cref="Maybe{T}" /> to a
///     value or null and back. It checks the converter alone and in a two-way
///     binding of a combo box in XAML.
/// </summary>
public sealed class MaybeConverterGenericTests
{
    [Test]
    public async Task TheInstanceIsOneObjectOfTheSubclass()
    {
        StringMaybeConverter first = StringMaybeConverter.Instance;

        await Assert.That(first).IsTypeOf<StringMaybeConverter>();
        await Assert.That(ReferenceEquals(objA: first, objB: StringMaybeConverter.Instance)).IsTrue();
    }

    [Test]
    public async Task AValueGoesToTheControlAsTheValue() =>
        await Assert.That(Convert(value: Maybe.Some(value: "B"))).IsEqualTo(expected: "B");

    [Test]
    public async Task NoValueGoesToTheControlAsNull() => await Assert.That(Convert(value: Maybe<string>.None)).IsNull();

    [Test]
    [NotInParallel(constraintKey: BindingTrace.Key)]
    public async Task AMaybeOfADifferentTypeFailsWithBothTypesInTheTrace()
    {
        using BindingTrace trace = new();

        await Assert.That(Convert(value: Maybe.Some(value: 3))).IsEqualTo(expected: DependencyProperty.UnsetValue);

        await Assert.That(trace.Messages)
            .Contains(
                expected:
                $"{typeof(StringMaybeConverter)} converts a {typeof(Maybe<string>)}, and got a {typeof(Maybe<int>)}.");
    }

    [Test]
    public async Task AValueThatIsNotAMaybeFails() =>
        await Assert.That(Convert(value: "B")).IsEqualTo(expected: DependencyProperty.UnsetValue);

    [Test]
    public async Task NullGoesBackAsNoValue() =>
        await Assert.That(ConvertBack(value: null, targetType: typeof(Maybe<string>)))
            .IsEqualTo(expected: Maybe<string>.None);

    [Test]
    public async Task AValueGoesBackAsThatValue() =>
        await Assert.That(ConvertBack(value: "B", targetType: typeof(Maybe<string>)))
            .IsEqualTo(expected: Maybe.Some(value: "B"));

    [Test]
    [NotInParallel(constraintKey: BindingTrace.Key)]
    public async Task AValueOfADifferentTypeFailsOnTheWayBackWithItsTypeInTheTrace()
    {
        using BindingTrace trace = new();

        await Assert.That(ConvertBack(value: 3, targetType: typeof(Maybe<string>)))
            .IsEqualTo(expected: DependencyProperty.UnsetValue);

        await Assert.That(trace.Messages)
            .Contains(
                expected: $"{typeof(StringMaybeConverter)} cannot put a System.Int32 in a {typeof(Maybe<string>)}.");
    }

    [Test]
    [NotInParallel(constraintKey: BindingTrace.Key)]
    public async Task APropertyOfADifferentTypeFailsWithItsTypeInTheTrace()
    {
        using BindingTrace trace = new();

        await Assert.That(ConvertBack(value: "B", targetType: typeof(Maybe<object>)))
            .IsEqualTo(expected: DependencyProperty.UnsetValue);

        await Assert.That(trace.Messages)
            .Contains(
                expected:
                $"{typeof(StringMaybeConverter)} converts back to a {typeof(Maybe<string>)}, "
                + $"and not to {typeof(Maybe<object>)}.");
    }

    [Test]
    public async Task AValueOfTheViewModelSelectsItsItem()
    {
        using ShownMaybe shown = new(items: ["None", "A", "B"], selected: Maybe.None);

        await shown.Change(change: static (_, model) => model.SetSelected(value: Maybe.Some(value: "B")));

        await Assert.That(await shown.Read(read: static view => view.Box.SelectedItem)).IsEqualTo(expected: "B");
        await Assert.That(shown.Model.Writes).IsEmpty();
    }

    [Test]
    public async Task NoValueOfTheViewModelSelectsNoItem()
    {
        using ShownMaybe shown = new(items: ["None", "A", "B"], selected: Maybe.Some(value: "B"));

        object? first = await shown.Read(read: static view => view.Box.SelectedItem);
        await shown.Change(change: static (_, model) => model.SetSelected(value: Maybe.None));

        await Assert.That(first).IsEqualTo(expected: "B");
        await Assert.That(await shown.Read(read: static view => view.Box.SelectedItem)).IsNull();
        await Assert.That(shown.Model.Writes).IsEmpty();
    }

    [Test]
    public async Task ASelectionOfTheUserGoesToTheViewModelAsAValue()
    {
        using ShownMaybe shown = new(items: ["None", "A", "B"], selected: Maybe.Some(value: "B"));

        await shown.Change(change: static (view, _) => view.Box.SelectedIndex = 1);

        await Assert.That(shown.Model.Writes)
            .IsEquivalentTo(expected: [Maybe.Some(value: "A")], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AControlWithNoSelectedItemGivesTheViewModelNoValue()
    {
        using ShownMaybe shown = new(items: ["None", "A", "B"], selected: Maybe.Some(value: "B"));

        await shown.Change(change: static (view, _) => view.Box.SelectedIndex = -1);

        await Assert.That(shown.Model.Writes)
            .IsEquivalentTo(expected: [Maybe<string>.None], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AnItemOfADifferentTypeShowsAnErrorAndWritesNothing()
    {
        using ShownMaybe shown = new(items: ["A", 3], selected: Maybe.Some(value: "A"));

        await shown.Change(change: static (view, _) => view.Box.SelectedIndex = 1);

        await Assert.That(await shown.HasError(element: static view => view.Box)).IsTrue();
        await Assert.That(shown.Model.Writes).IsEmpty();
    }

    private static object? Convert(object? value) =>
        StringMaybeConverter.Instance.Convert(
            value: value,
            targetType: typeof(object),
            parameter: null,
            culture: CultureInfo.InvariantCulture);

    private static object ConvertBack(object? value, Type targetType) =>
        StringMaybeConverter.Instance.ConvertBack(
            value: value,
            targetType: targetType,
            parameter: null,
            culture: CultureInfo.InvariantCulture);
}
