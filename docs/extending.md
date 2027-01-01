# Adding parts

The app is a set of small components behind three interfaces.

```text
Core/      Widget (the contract), Layout, Arranger and EditSession (where things go), Canvas (drawing), Scheduler, Config, Lang
Widgets/   one file for each widget: its data, how it is fetched, how it is drawn
Sources/   one class for each kind of service that tasks come from
Shell/     windows behind the desktop icons, arranging, clicks, tray icon, screens
Windows/   the Connect, New entry and widget settings windows
```

Widgets do not know each other or the screen they are on. The shell does not know what a widget shows.

## A new widget

Create `Widgets/WaterWidget.cs`:

```csharp
internal sealed class WaterWidget : Widget
{
    private int _glasses;

    public override string Id => "water";            // Saved in layout.json: do not change it later.
    public override string Name => Lang.T("Water");
    public override int Height => 130;               // Small widgets share a column of 740.

    private static Rectangle AddButton(Canvas c) =>
        Rectangle.Round(new RectangleF(c.R.Left, c.R.Top + c.S(80), c.R.Width, c.S(40)));

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name);
        c.Say(Lang.T("{0} glasses today", _glasses), c.F(20), Canvas.Text, c.R.Right, y, c.R.Width);
        c.Button(AddButton(c), "+", 18, null, Canvas.Muted);
    }

    public override IEnumerable<Hotspot> Buttons(Canvas c)
    {
        yield return new Hotspot(AddButton(c), () => { _glasses++; Host.Redraw(this); });
    }
}
```

Then add `new WaterWidget()` to `WidgetCatalog.Create` and the two texts to every `Core/Lang??.cs`. The widget appears under **Add widget**.

- **Coordinates** are written for a right-to-left screen. `Canvas` mirrors them in left-to-right languages, so there is one drawing to write. Pass rectangles through `c.Mirror` only when you draw on `c.G` yourself or place a button that is not full width.
- **Information from the network**: return a `Job` from `Jobs()`. It runs in the background while the widget is on a screen, and failures are retried with growing pauses. Replace a whole object when it is done, and never change one that `Draw` is reading.
- **Something local** that changes: override `Tick()`, which runs every few seconds, and return `true` to be repainted.
- **Settings of its own**: return questions from `Fields` and read the answers with `Setting("key")`. The gear in the arranging mode opens them.
- **More than one copy**: add the widget to `WidgetCatalog.Templates` instead, and take the id in the constructor. See `StickyWidget`.
- **`Demo()`** fills in made-up data for screenshots.

If you only want to show text, you may not need code: see [cards](connect.md#cards).

## A new service

If it offers a calendar link, derive from `IcsSource` and say which events are tasks:

```csharp
internal sealed class ExampleSource : IcsSource
{
    public ExampleSource(SourceConfig source) : base(source) { }

    protected override Assignment? Read(CalEvent e) =>
        e.Title.StartsWith("DUE:") ? Task(e, e.Title[4..].Trim(), e.Category) : null;
}
```

Otherwise derive from `TaskSource` and write `Fetch`. Add one line to `TaskSource.Types`, and it appears in the Connect window. Throw `SourceException` with a reason that contains no link: the reason is written to the log.

Be a polite guest: ask rarely, and do not try to get around a site that refuses programs.

## A new background

A design is one line in `Backdrop.All` (id, English name, two gradient colours, accent) and one method in `Core/Backdrop.cs` that draws faint lines. Draw in fractions of the width and height, without randomness: small parts of the screen are repainted on their own and have to match. Add the name to every `Core/Lang??.cs`.

## A new language

Copy `Core/LangHe.cs`, translate the values, and add a line to `Lang.All` with the way dates are written. Right-to-left follows from the language itself. Then add a column to `Sources/countries.txt` and at least one outlet for world news to `Sources/news.txt`. The tests say what is missing.

## News outlets

`Sources/news.txt` has one line for each outlet: country, language, address of its RSS or Atom feed, name. The app shows the first two that answer, in the order of the file. Add only feeds that the outlet itself offers to the public and whose terms do not forbid it, and a name in `Sources/countries.txt` for a new country. This asks every outlet once and writes down what came back:

```text
DeskWidgets.exe --check-news report.txt
```

Add `--feeds lines.txt` to try new lines from a file before adding them.

## Trying it

```text
DeskWidgets.exe --render out.png --demo --lang en --screen 1 --size 1920x1080 --scale 1
DeskWidgets.exe --render arrange.png --demo --arrange move
```

With `--trace`, `log.txt` gets one line a minute with the processor time and memory that the app itself uses:

```text
DeskWidgets.exe --trace
```

Without `--demo` it uses your own settings and real information, so do not publish that picture.
