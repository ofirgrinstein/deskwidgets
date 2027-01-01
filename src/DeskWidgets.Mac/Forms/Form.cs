using System.Drawing;
using AppKit;
using CoreGraphics;
using Foundation;

namespace System.Windows.Forms
{
    /// <summary>
    /// A window without a frame whose owner draws everything. Places and sizes are in pixels from the top left, as on
    /// Windows; see <see cref="DeskWidgets.Native.Monitor"/>. Until it is shown there is no window at all, so that it
    /// can also draw pictures for the documentation.
    /// </summary>
    public class Form : IDisposable
    {
        private sealed class Frame : NSWindow
        {
            private readonly Form _form;
            public Frame(Form form, CGRect place) : base(place, NSWindowStyle.Borderless, NSBackingStore.Buffered, false) => _form = form;
            public override bool CanBecomeKeyWindow => true;
            public override bool CanBecomeMainWindow => true;
            /// <summary>Before the menus, and also for the keys that AppKit keeps for itself.</summary>
            public override void SendEvent(NSEvent e)
            {
                if (e.Type == NSEventType.KeyDown && KeyOf(e) is var key and not Keys.None)
                {
                    var message = default(Message);
                    bool done = false;
                    Safely("key", () => done = _form.ProcessCmdKey(ref message, key));
                    if (done) return;
                }
                base.SendEvent(e);
            }
            public override bool PerformKeyEquivalent(NSEvent e) => false;
        }

        private sealed class Face : NSView
        {
            private readonly Form _form;
            public Face(Form form, CGRect frame) : base(frame)
            {
                _form = form;
                AddTrackingArea(new NSTrackingArea(Bounds, NSTrackingAreaOptions.MouseMoved | NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveAlways | NSTrackingAreaOptions.InVisibleRect, this, null));
            }
            public override bool IsFlipped => true;
            public override bool AcceptsFirstMouse(NSEvent? e) => true;
            public override void ResetCursorRects() => AddCursorRect(Bounds, _form.Cursor.Shape);

            public override void DrawRect(CGRect dirty)
            {
                using var current = NSGraphicsContext.CurrentContext;
                using var context = current?.CGContext;
                if (context == null) return;
                float s = _form._scale;
                context.SaveState();
                context.ScaleCTM(1 / s, 1 / s);
                Safely("paint", () =>
                {
                    using var g = new Graphics(context);
                    var clip = Rectangle.Ceiling(new RectangleF((float)dirty.X * s, (float)dirty.Y * s, (float)dirty.Width * s, (float)dirty.Height * s));
                    using (var back = new SolidBrush(_form.BackColor)) g.FillRectangle(back, clip);
                    _form.OnPaint(new PaintEventArgs(g, clip));
                });
                context.RestoreState();
            }

            private MouseEventArgs Args(NSEvent e, MouseButtons button, int delta = 0)
            {
                var p = ConvertPointFromView(e.LocationInWindow, null);
                return new MouseEventArgs(button, new Point((int)Math.Round(p.X * _form._scale), (int)Math.Round(p.Y * _form._scale)), delta);
            }

            public override void MouseDown(NSEvent e) => Safely("mouse", () =>
            {
                var args = Args(e, MouseButtons.Left);
                if (_form.IsTitle(args.Location)) { Window?.PerformWindowDrag(e); return; }
                _form.Capture = true;
                _form.OnMouseDown(args);
                if (e.ClickCount == 2 && !_form.IsDisposed) _form.OnMouseDoubleClick(args);
            });
            public override void MouseDragged(NSEvent e) => Safely("mouse", () => _form.OnMouseMove(Args(e, MouseButtons.Left)));
            public override void MouseMoved(NSEvent e) => Safely("mouse", () => _form.OnMouseMove(Args(e, MouseButtons.None)));
            public override void MouseUp(NSEvent e) => Safely("mouse", () => { _form.OnMouseUp(Args(e, MouseButtons.Left)); _form.Capture = false; });
            public override void MouseExited(NSEvent e) => Safely("mouse", () => { if (!_form.Capture) _form.OnMouseLeave(EventArgs.Empty); });

            /// <summary>A trackpad sends many small steps and a wheel a few large ones. Windows counts 120 for one notch.</summary>
            public override void ScrollWheel(NSEvent e) => Safely("mouse", () =>
            {
                int delta = (int)Math.Round(e.HasPreciseScrollingDeltas ? e.ScrollingDeltaY * 1.4 : Math.Sign(e.ScrollingDeltaY) * 120);
                if (delta != 0) _form.OnMouseWheel(Args(e, MouseButtons.None, delta));
            });
        }

        private NSWindow? _window;
        private NSView? _face;
        private float _scale = 1;
        private Rectangle _bounds;
        private Cursor _cursor = Cursors.Default;

        // ---- what the windows set about themselves ---------------------------------------------------------------------

        public string Text = "";
        public AutoScaleMode AutoScaleMode;
        public FormBorderStyle FormBorderStyle;
        public FormStartPosition StartPosition;
        public bool ShowInTaskbar, TopMost, KeyPreview, MaximizeBox, MinimizeBox, ShowIcon, DoubleBuffered;
        public Color BackColor = Color.Black;
        /// <summary>Only on the Mac: above everything, and the keyboard stays with the app in front.</summary>
        protected bool Floats;
        protected void SetStyle(ControlStyles style, bool on) { }
        public void CreateControl() { }
        public IntPtr Handle => _window?.Handle ?? IntPtr.Zero;

        public Cursor Cursor
        {
            get => _cursor;
            set { if (_cursor == value) return; _cursor = value; if (_face != null) { _window!.InvalidateCursorRectsForView(_face); value.Shape.Set(); } }
        }

        // ---- place -----------------------------------------------------------------------------------------------------

        public Rectangle Bounds
        {
            get => _window == null ? _bounds : new Rectangle(DeskWidgets.Native.ToPixels(new CGPoint(_window.Frame.X, _window.Frame.GetMaxY())), _bounds.Size);
            set { _bounds = value; _window?.SetFrame(Place(), true); }
        }
        public Size Size { get => _bounds.Size; set => Bounds = new Rectangle(_bounds.Location, value); }
        public Point Location { get => Bounds.Location; set => Bounds = new Rectangle(value, _bounds.Size); }
        public int Width => _bounds.Width;
        public int Height => _bounds.Height;
        public Size ClientSize => _bounds.Size;

        private CGRect Place()
        {
            var corner = DeskWidgets.Native.ToPoints(_bounds.Location, out _scale);
            return new CGRect(corner.X, corner.Y - _bounds.Height / _scale, _bounds.Width / _scale, _bounds.Height / _scale);
        }

        /// <summary>From a place in this window to one on all screens together. Screens can differ in pixels per point.</summary>
        public Point PointToScreen(Point p)
        {
            if (_window == null) return _bounds.Location + (Size)p;
            var f = _window.Frame;
            return DeskWidgets.Native.ToPixels(new CGPoint(f.X + p.X / _scale, f.GetMaxY() - p.Y / _scale));
        }

        public Point PointToClient(Point p)
        {
            if (_window == null) return p - (Size)_bounds.Location;
            var f = _window.Frame;
            var at = DeskWidgets.Native.ToPoints(p, out _);
            return new Point((int)Math.Round((at.X - f.X) * _scale), (int)Math.Round((f.GetMaxY() - at.Y) * _scale));
        }

        // ---- showing and closing ---------------------------------------------------------------------------------------

        public bool Visible => _window != null;
        public bool IsDisposed { get; private set; }
        public bool Capture { get; private set; }
        public event EventHandler? FormClosed;
        private bool _closing;

        public void Show()
        {
            if (_window != null || IsDisposed) return;
            var place = Place();
            _window = new Frame(this, place)
            {
                Title = Text,
                Level = Floats ? NSWindowLevel.Status : TopMost ? NSWindowLevel.Floating : NSWindowLevel.Normal,
                CollectionBehavior = NSWindowCollectionBehavior.MoveToActiveSpace | NSWindowCollectionBehavior.FullScreenAuxiliary,
                ColorSpace = NSColorSpace.SRGBColorSpace,
                AnimationBehavior = NSWindowAnimationBehavior.None,
                HasShadow = !TopMost,
            };
            _window.ReleaseWhenClosed(false);
            _face = new Face(this, new CGRect(CGPoint.Empty, place.Size));
            if (!TopMost)
            {
                // An ordinary window has round corners.
                _window.IsOpaque = false;
                _window.BackgroundColor = NSColor.Clear;
                _face.WantsLayer = true;
                _face.Layer!.CornerRadius = 14;
                _face.Layer.MasksToBounds = true;
            }
            _window.ContentView = _face;
            if (Floats) _window.OrderFrontRegardless(); else _window.MakeKeyAndOrderFront(null);
            OnShown(EventArgs.Empty);
        }

        public void Activate() { NSApplication.SharedApplication.ActivateIgnoringOtherApps(true); _window?.MakeKeyAndOrderFront(null); }

        public void Close()
        {
            if (_closing || IsDisposed) return;
            _closing = true;
            var args = new FormClosingEventArgs(CloseReason.UserClosing);
            OnFormClosing(args);
            _closing = false;
            if (args.Cancel) return;
            Dispose();
            FormClosed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose() { if (!IsDisposed) Dispose(true); }

        protected virtual void Dispose(bool disposing)
        {
            if (IsDisposed) return;
            IsDisposed = true;
            _window?.OrderOut(null);
            // The view may be in the middle of passing on a click, so it goes away by itself, later.
            _window = null; _face = null;
        }

        /// <summary>Runs after the event that is being handled.</summary>
        public void BeginInvoke(Action act) => NSApplication.SharedApplication.BeginInvokeOnMainThread(() => Safely("later", act));

        internal static void Safely(string what, Action act) { try { act(); } catch (Exception ex) { DeskWidgets.Log.Write(what + ": " + ex); } }

        public void Invalidate() { if (_face != null) _face.NeedsDisplay = true; }
        public void Invalidate(Rectangle r) => _face?.SetNeedsDisplayInRect(new CGRect(r.X / _scale, r.Y / _scale, r.Width / _scale, r.Height / _scale));

        internal void Popup(NSMenuItem[] items, Point at)
        {
            if (_face == null) return;
            var menu = new NSMenu();
            foreach (var i in items) menu.AddItem(i);
            menu.PopUpMenu(null, new CGPoint(at.X / _scale, at.Y / _scale), _face);
        }

        // ---- events ----------------------------------------------------------------------------------------------------

        protected virtual void OnPaint(PaintEventArgs e) { }
        protected virtual void OnShown(EventArgs e) { }
        protected virtual void OnFormClosing(FormClosingEventArgs e) { }
        protected virtual void OnMouseDown(MouseEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseUp(MouseEventArgs e) { }
        protected virtual void OnMouseDoubleClick(MouseEventArgs e) { }
        protected virtual void OnMouseWheel(MouseEventArgs e) { }
        protected virtual void OnMouseLeave(EventArgs e) { }
        protected virtual bool ProcessCmdKey(ref Message m, Keys keys) => false;

        // Only Windows calls these: they deal with its title bars, its taskbar and its way of scaling.
        protected virtual void OnHandleCreated(EventArgs e) { }
        protected virtual void OnDpiChanged(DpiChangedEventArgs e) { }
        protected virtual void OnMouseCaptureChanged(EventArgs e) { }
        protected virtual void WndProc(ref Message m) { }

        /// <summary>Asks a window, in the way of Windows, whether this place moves it.</summary>
        private bool IsTitle(Point p)
        {
            var at = PointToScreen(p);
            var m = new Message { Msg = 0x84, LParam = (at.Y & 0xFFFF) << 16 | at.X & 0xFFFF, Result = 1 };
            WndProc(ref m);
            return m.Result == 2;
        }

        // ---- keyboard --------------------------------------------------------------------------------------------------

        public static Keys ModifierKeys => Held(NSEvent.CurrentModifierFlags);

        /// <summary>Command does what Control does on Windows.</summary>
        private static Keys Held(NSEventModifierMask m) =>
            ((m & NSEventModifierMask.ShiftKeyMask) != 0 ? Keys.Shift : 0) | ((m & NSEventModifierMask.AlternateKeyMask) != 0 ? Keys.Alt : 0)
            | ((m & (NSEventModifierMask.CommandKeyMask | NSEventModifierMask.ControlKeyMask)) != 0 ? Keys.Control : 0);

        private static Keys KeyOf(NSEvent e)
        {
            var key = e.KeyCode switch
            {
                // By place on the keyboard, so that they work in every language.
                53 => Keys.Escape, 48 => Keys.Tab, 36 or 76 => Keys.Enter, 49 => Keys.Space, 51 or 117 => Keys.Delete,
                123 => Keys.Left, 124 => Keys.Right, 125 => Keys.Down, 126 => Keys.Up, 6 => Keys.Z, 1 => Keys.S,
                24 => Keys.Oemplus, 69 => Keys.Add, 27 => Keys.OemMinus, 78 => Keys.Subtract, _ => Keys.None,
            };
            if (key == Keys.None) return key;
            var held = Held(e.ModifierFlags);
            if (key is Keys.Oemplus or Keys.Add) held &= ~Keys.Shift; // Plus needs Shift on most keyboards.
            return key | held;
        }
    }
}
