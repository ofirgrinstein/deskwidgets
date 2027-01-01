using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using AppKit;
using CoreGraphics;
using Foundation;

// The part of Windows Forms that the arranging window and the welcome window use. Both draw everything themselves,
// so a bare window that passes on the mouse and the keyboard is all they need to be the same on both systems.

namespace System.Windows.Forms
{
    public enum AutoScaleMode { None }
    public enum FormBorderStyle { None, FixedSingle }
    public enum FormStartPosition { Manual, CenterScreen }
    public enum CloseReason { None, UserClosing }
    public enum DialogResult { None, OK, Cancel }
    [Flags] public enum MouseButtons { None = 0, Left = 0x100000, Right = 0x200000 }
    [Flags] public enum ControlStyles { UserPaint = 2, AllPaintingInWmPaint = 0x2000, OptimizedDoubleBuffer = 0x20000 }

    [Flags]
    public enum Keys
    {
        None = 0, Tab = 9, Enter = 13, Escape = 27, Space = 32, Left = 37, Up = 38, Right = 39, Down = 40, Delete = 46, S = 83, Z = 90,
        Add = 107, Subtract = 109, Oemplus = 187, OemMinus = 189, Shift = 0x10000, Control = 0x20000, Alt = 0x40000,
    }

    public struct Message { public int Msg; public IntPtr LParam, WParam, Result; }

    public class PaintEventArgs(Graphics g, Rectangle clip) : EventArgs { public Graphics Graphics => g; public Rectangle ClipRectangle => clip; }
    public class MouseEventArgs(MouseButtons button, Point at, int delta = 0) : EventArgs
    { public MouseButtons Button => button; public Point Location => at; public int X => at.X; public int Y => at.Y; public int Delta => delta; }
    public class DpiChangedEventArgs : CancelEventArgs;
    public class FormClosingEventArgs(CloseReason reason) : CancelEventArgs { public CloseReason CloseReason => reason; }

    public static class SystemInformation
    {
        public static bool UIEffectsEnabled => !NSWorkspace.SharedWorkspace.AccessibilityDisplayShouldReduceMotion;
    }

    public static class ControlPaint
    {
        public static Color Light(Color c, float part)
        {
            int Up(byte v) => (int)(v + (255 - v) * part);
            return Color.FromArgb(c.A, Up(c.R), Up(c.G), Up(c.B));
        }
    }

    public sealed class Cursor(NSCursor shape) { internal NSCursor Shape => shape; }
    public static class Cursors
    {
        public static readonly Cursor Default = new(NSCursor.ArrowCursor), Hand = new(NSCursor.PointingHandCursor), SizeAll = new(NSCursor.OpenHandCursor),
            SizeNWSE = new(OperatingSystem.IsMacOSVersionAtLeast(15) ? NSCursor.GetFrameResizeCursor(NSCursorFrameResizePosition.BottomRight, NSCursorFrameResizeDirections.All) : NSCursor.CrosshairCursor);
    }

    public sealed class Timer : IDisposable
    {
        private NSTimer? _timer;
        public int Interval = 100;
        public event EventHandler? Tick;
        public bool Enabled => _timer != null;

        public void Start()
        {
            if (_timer != null) return;
            _timer = NSTimer.CreateRepeatingTimer(Interval / 1000.0, _ => Form.Safely("timer", () => Tick?.Invoke(this, EventArgs.Empty)));
            NSRunLoop.Main.AddTimer(_timer, NSRunLoopMode.Common);
        }
        public void Stop() { _timer?.Invalidate(); _timer = null; }
        public void Dispose() => Stop();
    }

    public sealed class ToolStripMenuItem(string text, object? image, EventHandler click)
    {
        public bool Checked;
        internal NSMenuItem Make() => new(text, (_, _) => Form.Safely("menu", () => click(this, EventArgs.Empty))) { State = Checked ? NSCellStateValue.On : NSCellStateValue.Off };
    }

    public sealed class ContextMenuStrip : IDisposable
    {
        public bool ShowImageMargin, ShowCheckMargin;
        public readonly List<ToolStripMenuItem> Items = new();
        public void Show(Form over, Point at) => over.Popup(Items.Select(i => i.Make()).ToArray(), at);
        public void Dispose() { }
    }

    public sealed class OpenFileDialog : IDisposable
    {
        public string Filter = "", FileName = "";

        /// <summary>Always asks for a picture: nothing else is opened this way.</summary>
        public DialogResult ShowDialog(Form? owner = null)
        {
            using var panel = NSOpenPanel.OpenPanel;
            panel.CanChooseDirectories = false;
            panel.AllowedContentTypes = new[] { UniformTypeIdentifiers.UTTypes.Image };
            panel.Level = NSWindowLevel.ModalPanel;
            NSApplication.SharedApplication.ActivateIgnoringOtherApps(true);
            if (panel.RunModal() != 1 || panel.Url?.Path is not { } path) return DialogResult.Cancel;
            FileName = path;
            return DialogResult.OK;
        }
        public void Dispose() { }
    }
}
