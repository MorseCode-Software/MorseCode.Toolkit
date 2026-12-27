using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks that a <see cref="VirtualizingRowPanel" /> refuses a list that has groups. The panel of a
///     group gets the items of its group only, and the panel reads the items of the list.
/// </summary>
public sealed class VirtualizingRowPanelGroupTests
{
    private const int Count = 300;

    // A list with one group has as many items in the group as in the list. It must not work by accident.
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task AListWithGroupsThrowsAnExceptionThatNamesGroups(int groups)
    {
        using DispatcherThread thread = new();

        string message =
            await thread.Dispatcher.InvokeAsync(
                callback: () => MessageOfTheLayout(list: GroupedList(groups: groups, hasGroupStyle: true)));

        await Assert.That(message).Contains(expected: "does not support groups");
    }

    // With no group style, an items control shows the items of its groups as one list.
    [Test]
    public async Task AListWithGroupDescriptionsAndNoGroupStyleShowsItsRows()
    {
        using DispatcherThread thread = new();

        (string Message, int Containers) result =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    ListBox list = GroupedList(groups: 3, hasGroupStyle: false);
                    string message = MessageOfTheLayout(list: list);

                    return (
                        message,
                        Enumerable.Range(start: 0, count: Count)
                            .Count(
                                predicate: index =>
                                    list.ItemContainerGenerator.ContainerFromIndex(index: index) is not null));
                });

        await Assert.That(result.Message).IsEqualTo(expected: string.Empty);
        await Assert.That(result.Containers).IsGreaterThan(minimum: 0);
    }

    private static ListBox GroupedList(int groups, bool hasGroupStyle)
    {
        ListCollectionView view = new(list: Enumerable.Range(start: 0, count: Count).ToList());
        view.GroupDescriptions?.Add(item: new ByRemainder(groups: groups));

        ListBox list =
            new()
            {
                ItemsSource = view,
                ItemsPanel = new ItemsPanelTemplate(root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)))
            };

        if (hasGroupStyle)
        {
            list.GroupStyle.Add(item: new GroupStyle());
        }

        return list;
    }

    // Shows the list, and returns the message of the exception that the layout throws, or an empty text.
    private static string MessageOfTheLayout(ListBox list)
    {
        Window window =
            new()
            {
                Content = list,
                Left = -5000,
                Width = 300,
                Height = 400,
                ShowActivated = false,
                ShowInTaskbar = false
            };

        try
        {
            window.Show();

            Dispatcher.CurrentDispatcher.Invoke(
                callback: static () => { },
                priority: DispatcherPriority.ApplicationIdle);

            return string.Empty;
        }
        catch (NotSupportedException exception)
        {
            return exception.Message;
        }
        finally
        {
            // A layout that threw must not run again when the window closes.
            window.Content = null;
            window.Close();
        }
    }

    private sealed class ByRemainder(in int groups) : GroupDescription
    {
        private readonly int groups = groups;

        public override object GroupNameFromItem(object item, int level, CultureInfo culture) =>
            item is int number ? number % this.groups : 0;
    }
}
