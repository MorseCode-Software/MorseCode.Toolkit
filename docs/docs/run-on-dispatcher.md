---
title: RunOnDispatcher
---

# RunOnDispatcher

`RunOnDispatcher` listens to a SodaFlow stream or cell and runs your handler on the UI thread. Use it
in a control or in the code of a view, where the values can come from any thread and the handler
changes something on screen.

There is one for each UI framework, in the package for that framework:

| Package | Namespace | The dispatcher it takes |
| --- | --- | --- |
| `MorseCode.Controls.UI.Avalonia` | `MorseCode.Controls.UI.Avalonia` | `Avalonia.Threading.IDispatcher` |
| `MorseCode.Controls.UI.Wpf` | `MorseCode.Controls.UI.Wpf` | `System.Windows.Threading.Dispatcher` |

You pass the dispatcher yourself. In Avalonia that is usually `Dispatcher.UIThread`, and in WPF the
`Dispatcher` property of the control.

In a view model, give the view a bindable value instead. See [View models](view-models.md).

## In Avalonia

```csharp
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MorseCode.Controls.UI.Avalonia;
using SodaFlow;

public sealed class StatusText(in Cell<string> statusCell) : TextBlock
{
    private readonly Cell<string> statusCell = statusCell;
    private IListener? listener;

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        this.listener = this.statusCell.RunOnDispatcher(Dispatcher.UIThread, text => this.Text = text);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        this.listener?.Dispose();
        this.listener = null;

        base.OnDetachedFromVisualTree(e);
    }
}
```

## In WPF

```csharp
using System.Windows.Controls;
using MorseCode.Controls.UI.Wpf;
using SodaFlow;

public sealed class StatusText : TextBlock
{
    private IListener? listener;

    public StatusText(Cell<string> statusCell)
    {
        this.Loaded += (_, _) =>
        {
            this.listener?.Dispose();
            this.listener = statusCell.RunOnDispatcher(this.Dispatcher, text => this.Text = text);
        };

        this.Unloaded += (_, _) =>
        {
            this.listener?.Dispose();
            this.listener = null;
        };
    }
}
```

## What to expect

- **Values arrive in order.** The handler gets them in the order of the transactions that made them,
  whichever threads those ran on.
- **A cell gives its current value first**, and then each update. The current value goes through the
  dispatcher too, so the handler hasn't run yet when `RunOnDispatcher` returns, even if you call it on
  the UI thread.
- **The handler can send.** It runs after the transaction, so unlike a handler of `Listen`, it can
  send to a sink.
- **The sender doesn't wait** for the handler.
- **The handler runs before the next layout.** The size and the position of a control are still those from
  before the change. If the handler needs the new ones, call `UpdateLayout()` on the control first.
- **Use the value that the handler gets**, and not one that the view shows. When a bound value changes
  twice before the UI thread gets to it, the view gets only the latest one, so it can be ahead of the
  handler.
- **An exception in the handler** raises `Dispatcher.UnhandledException`, in Avalonia and in WPF. The
  code that sent the value doesn't see it. If you set `Handled` to `true` in that event, the listener
  goes on with the next value. For your own handling in one place, catch the exception in the handler.

## Keep the listener

`RunOnDispatcher` returns an `IListener`. Keep it in a field for as long as the handler has to run:
if nothing holds it, the garbage collector can take it, and the handler stops without a message.

Dispose it when the control leaves the screen, as both examples do. The listener keeps the stream or
the cell in memory, and the handler usually keeps the control. Dispose it on the UI thread, and the
handler doesn't run again after that, not even for a value that was already waiting.
