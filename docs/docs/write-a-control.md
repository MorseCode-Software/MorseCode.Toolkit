---
title: Write a control for the source
---

# Write a control for the source

[VirtualizingItemsControl](virtualizing-items-control.md) reads and reports through an
`IVirtualItemsSource`. That interface and everything in it are in `MorseCode.Controls.ViewModels`,
which has no dependency on a UI framework. So another control can use the same view models: a
control for a different UI framework, or a different layout of the rows. For the view models to work
with it, a control of your own has to keep the rules on this page.

## Reading the rows

- Read `Rows` when you attach, and again on each `PropertyChanged`. Take the count, the offset, and
  the rows from one value, and apply them in one update.
- Show the row at index `p - Offset` of `Items` at position `p`, and a placeholder at any position
  the items do not cover. The rows can answer an earlier report, so do not expect them to cover the
  range you reported last.
- Read a row from `Items` when you need it. The view model never changes a list after it hands it
  over.

## Reporting

- Run `RangeReported` whenever the report changes, and not with a report equal to the last one. The
  action does not drop duplicates, so compare before you run it. Compare a new source with
  `ReportedRange.Empty`, which is where every source starts.
- Keep `Visible` and `Constructed` inside the list as you know it, with `Constructed` covering
  `Visible`, and put the positions you want past the end in `Ahead`.
- Report again when the count in `Rows` changes, even if no container changed. The ranges stop at
  the count, so a new count can change them. Without this, the row of a new position comes only
  with the next scroll.
- Do not report a smaller range just because you have no containers for a moment, as after the items
  change and before the next layout. The view model would drop rows that are on screen, the rows
  would change again, and the cycle would not stop. Keep the last report until the containers are
  back. Only a list that is empty, or that has just stopped being empty, needs a new report then.
- Expect the view model to build rows inside the action. It builds them in the transaction of the
  report, on the thread that runs the action, so a row that is heavy to build holds up that thread.
  Run it on the UI thread, as `VirtualizingItemsControl` does.

## Scrolling

- Scroll to the position of each `ScrollRequest` value until its row is in view, then run
  `ScrollHandled` once with that value. Each request has a number of its own, so two requests for
  the same position are different values. A source that scrolls by key can move a waiting request
  to a new position and keep its number. While you wait for the row, that is a new value too, so
  scroll to the position of the value you have each time you scroll, and report that value. If your
  report names a position the key has left, that source keeps the request and its number, and raises
  its `Attempt`. Treat it as any new value: scroll for it and report it, unless the user has scrolled
  since. To tell whether you have handled a value, compare the whole value and not only its number.
- Do not report a request while its position shows a placeholder. The rows that arrive can have
  another size and move the position off the screen, so scroll again after the row is there and
  laid out, and report then. While you wait for the row, scroll again only if the position has
  left the screen, and not at every layout.
- A position whose row is there can have placeholders above it on the screen. Report the request, and
  remember the position. When rows arrive and push it off the screen, scroll back to it, and don't
  report it again. Forget the position at a scroll by the user, a newer request, or a change of the
  count. Limit the number of scrolls back: a source can drop the rows that the push took off the
  screen, and the same rows then arrive again.
- Stop waiting for a request when the user scrolls, and do not report it then. Tell a scroll by the
  user from the moves of the layout: a change of the offset that comes with a change of the extent
  or the viewport, or after a change of a container, is not the user's. The request stays in the
  source, and a source that scrolls by key can still give it a new position or a new `Attempt`, or
  give it again after it was `None`, with the same number. Remember the number of the last request
  when the user scrolls, also when you have reported that request or it is `None` by then, and do not
  scroll for a value with that number. Only a request with another number scrolls again. Forget the
  number when you get a new source, because each source numbers its own requests.
- Mark the request as handled before you run `ScrollHandled`. The view model can clear or replace
  it while the action runs, and that new value must not be marked as handled.
- Let a position past the end of the list wait until the count reaches it. A negative position can
  never apply, so report it without scrolling.
- Let a request wait while your control or one of its parents is hidden, and scroll when the control
  shows. Do not run `ScrollHandled` before that scroll. A view model can ask while the list is in a
  collapsed `Expander` or under a panel bound to `IsVisible`, and it expects the request to apply
  once the list is on screen, as it does with `VirtualizingItemsControl`.

## Lifetime

- Remove your handlers from `Rows` and `ScrollRequest` when the control leaves the visual tree, and
  read both values again when it returns. A view model that outlives its view then does not keep the
  view alive.
