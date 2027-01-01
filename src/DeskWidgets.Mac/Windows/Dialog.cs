using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AppKit;
using CoreGraphics;
using Foundation;

namespace DeskWidgets;

/// <summary>A dark window with the Mac's own fields and buttons, one under the other, in the direction of the language.</summary>
internal abstract class Dialog : IDisposable
{
    private sealed class Panel : NSPanel
    {
        public Panel(CGRect r) : base(r, NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.FullSizeContentView, NSBackingStore.Buffered, false) { }
        public override bool CanBecomeKeyWindow => true;
        [Export("cancelOperation:")] public void Cancel(NSObject? sender) => PerformClose(this); // Escape.
    }

    protected const float Wide = 440;
    private const float Top = 36, Bottom = 22, Side = 26;
    private readonly Panel _window;
    private readonly NSStackView _rows;
    private readonly NSObject _closing;
    private bool _modal, _closed;
    protected readonly Color Accent;
    protected DialogResult Result = DialogResult.Cancel;
    public event Action? Closed;

    protected Dialog(Color accent, string title)
    {
        Accent = accent;
        _window = new Panel(new CGRect(0, 0, Wide + 52, 200))
        {
            Title = title, TitleVisibility = NSWindowTitleVisibility.Hidden, TitlebarAppearsTransparent = true, MovableByWindowBackground = true,
            Appearance = NSAppearance.GetAppearance(NSAppearance.NameDarkAqua), BackgroundColor = Ns(Color.FromArgb(0x12, 0x17, 0x20)),
            Level = NSWindowLevel.ModalPanel, HidesOnDeactivate = false,
        };
        _window.ReleaseWhenClosed(false);
        _rows = new NSStackView
        {
            Orientation = NSUserInterfaceLayoutOrientation.Vertical, Alignment = NSLayoutAttribute.Leading, Spacing = 6,
            UserInterfaceLayoutDirection = Direction, TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var content = new NSView();
        content.AddSubview(_rows);
        // Left and right, not leading and trailing: both sides are the same, whatever the direction.
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            _rows.TopAnchor.ConstraintEqualTo(content.TopAnchor, Top), _rows.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Bottom),
            _rows.LeftAnchor.ConstraintEqualTo(content.LeftAnchor, Side), _rows.RightAnchor.ConstraintEqualTo(content.RightAnchor, -Side),
        });
        _window.ContentView = content;
        _closing = NSNotificationCenter.DefaultCenter.AddObserver(new NSString("NSWindowWillCloseNotification"), _ => Form.Safely("dialog", End), _window);
        Heading(title);
    }

    protected static NSUserInterfaceLayoutDirection Direction => Lang.Rtl ? NSUserInterfaceLayoutDirection.RightToLeft : NSUserInterfaceLayoutDirection.LeftToRight;
    private static NSTextAlignment Start => Lang.Rtl ? NSTextAlignment.Right : NSTextAlignment.Left;
    protected static NSColor Ns(Color c) => NSColor.FromSrgb(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);

    // ---- what goes in ----------------------------------------------------------------------------------------------

    protected void Add(NSView view, float after = 6) { _rows.AddArrangedSubview(view); _rows.SetCustomSpacing(after, view); }

    private static void Width(NSView view, float width) { view.TranslatesAutoresizingMaskIntoConstraints = false; view.WidthAnchor.ConstraintEqualTo(width).Active = true; }

    private NSTextField Label(string text, float size, System.Runtime.InteropServices.NFloat weight, Color color, float after)
    {
        var label = NSTextField.CreateWrappingLabel(text);
        label.Font = NSFont.SystemFontOfSize(size, weight)!;
        label.TextColor = Ns(color);
        label.Alignment = Start;
        label.Selectable = false;
        Width(label, Wide);
        Add(label, after);
        return label;
    }

    private void Heading(string text) => Label(text, 21, NSFontWeight.Semibold, Canvas.Text, 4);
    protected NSTextField Note(string text) => Label(text, 12, NSFontWeight.Regular, Canvas.Muted, 14);
    protected void Caption(string text) => Label(text, 12, NSFontWeight.Regular, Canvas.Muted, 4);
    protected NSTextField Problem() => Label("", 12, NSFontWeight.Regular, Canvas.Bad, 4);

    protected NSTextField Line(string text = "", string hint = "", bool link = false)
    {
        var field = new NSTextField { StringValue = text, PlaceholderString = hint, Font = NSFont.SystemFontOfSize(14)!, Alignment = link ? NSTextAlignment.Left : Start, BezelStyle = NSTextFieldBezelStyle.Rounded };
        if (!link) field.BaseWritingDirection = Lang.Rtl ? NSWritingDirection.RightToLeft : NSWritingDirection.LeftToRight;
        field.UsesSingleLineMode = true;
        field.LineBreakMode = NSLineBreakMode.Clipping;
        Width(field, Wide);
        Add(field, 12);
        return field;
    }

    protected NSTextView Lines(string text, float height)
    {
        var scroll = new NSScrollView { HasVerticalScroller = true, BorderType = NSBorderType.LineBorder };
        var view = new NSTextView(new CGRect(0, 0, Wide, height)) { Value = text, Font = NSFont.SystemFontOfSize(14)!, RichText = false, AutoresizingMask = NSViewResizingMask.WidthSizable, Alignment = Start };
        view.TextContainerInset = new CGSize(6, 6);
        scroll.DocumentView = view;
        Width(scroll, Wide);
        scroll.HeightAnchor.ConstraintEqualTo(height).Active = true;
        Add(scroll, 12);
        return view;
    }

    protected NSPopUpButton Choice(IEnumerable<string> items, int chosen, NSStackView? row = null)
    {
        var list = new NSPopUpButton(CGRect.Empty, false) { UserInterfaceLayoutDirection = Direction };
        list.Cell!.UserInterfaceLayoutDirection = Direction;
        list.Menu!.UserInterfaceLayoutDirection = Direction;
        list.Alignment = Start;
        foreach (string item in items) list.Menu!.AddItem(new NSMenuItem(item)); // AddItem(title) would drop one that repeats.
        list.SelectItem(chosen);
        if (row != null) row.AddArrangedSubview(list); else { Width(list, Wide); Add(list, 12); }
        return list;
    }

    protected NSDatePicker Date(DateTime value, NSDatePickerElementFlags parts, NSStackView? row = null)
    {
        var picker = new NSDatePicker { DatePickerStyle = NSDatePickerStyle.TextFieldAndStepper, DatePickerElements = parts, Locale = new NSLocale(Lang.Culture.Name), DateValue = (NSDate)DateTime.SpecifyKind(value, DateTimeKind.Local), Font = NSFont.SystemFontOfSize(14)! };
        if (row != null) row.AddArrangedSubview(picker); else Add(picker, 12);
        return picker;
    }
    protected static DateTime Value(NSDatePicker picker) => ((DateTime)picker.DateValue).ToLocalTime();

    protected NSButton Check(string text, bool on)
    {
        var box = NSButton.CreateCheckbox(text, () => { });
        box.State = on ? NSCellStateValue.On : NSCellStateValue.Off;
        box.UserInterfaceLayoutDirection = Direction;
        Add(box);
        return box;
    }

    protected NSStackView Row(float after = 12)
    {
        var row = new NSStackView { Orientation = NSUserInterfaceLayoutOrientation.Horizontal, Spacing = 10, UserInterfaceLayoutDirection = Direction };
        Add(row, after);
        return row;
    }

    /// <param name="key">What a key on the keyboard presses: Return for the main button.</param>
    protected NSButton Button(NSStackView row, string text, Action act, bool main = false)
    {
        var button = NSButton.CreateButton(text, () => Form.Safely("button", act));
        button.ControlSize = NSControlSize.Large;
        button.BezelStyle = NSBezelStyle.Rounded;
        if (main) { button.KeyEquivalent = "\r"; button.BezelColor = Ns(Accent); }
        row.AddArrangedSubview(button);
        return button;
    }

    protected void Focus(NSView view) => _window.MakeFirstResponder(view);

    // ---- showing ---------------------------------------------------------------------------------------------------

    private void Place()
    {
        var size = _rows.FittingSize;
        _window.SetContentSize(new CGSize(size.Width + 2 * Side, size.Height + Top + Bottom));
        _window.Center();
        NSApplication.SharedApplication.ActivateIgnoringOtherApps(true);
        _window.MakeKeyAndOrderFront(null);
    }

    public void Show() => Place();
    public void Activate() { NSApplication.SharedApplication.ActivateIgnoringOtherApps(true); _window.MakeKeyAndOrderFront(null); }

    /// <summary>Waits for an answer.</summary>
    public DialogResult ShowDialog(Form? owner = null)
    {
        Place();
        _modal = true;
        NSApplication.SharedApplication.RunModalForWindow(_window);
        owner?.Activate();
        return Result;
    }

    public void Close() => _window.Close();

    private void End()
    {
        if (_closed) return;
        _closed = true;
        NSNotificationCenter.DefaultCenter.RemoveObserver(_closing);
        if (_modal) NSApplication.SharedApplication.StopModal();
        Closed?.Invoke();
    }

    public void Dispose() { if (!_closed) Close(); }
}
