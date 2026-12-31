using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskWidgets;

/// <summary>Line icons of the widgets, drawn in a 24 x 24 square, so they look the same on every Windows version.</summary>
internal static class WidgetIcons
{
    public static void Draw(Graphics g, string id, RectangleF box, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 24, box.Height / 24);
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        void L(params float[] p) { for (int i = 0; i + 3 < p.Length; i += 2) g.DrawLine(pen, p[i], p[i + 1], p[i + 2], p[i + 3]); }
        void O(float x, float y, float r) => g.DrawEllipse(pen, x - r, y - r, r * 2, r * 2);
        void Dot(float x, float y, float r = 1.3f) => g.FillEllipse(fill, x - r, y - r, r * 2, r * 2);
        void Box(float x, float y, float w, float h, float r) { using var p = Canvas.Rounded(new RectangleF(x, y, w, h), r); g.DrawPath(pen, p); }
        switch (id)
        {
            case "clock": Box(2.5f, 6, 19, 12, 3); L(7, 10, 7, 14); Dot(12, 10.4f, 1); Dot(12, 13.8f, 1); L(17, 10, 17, 14); break;
            case "weather":
                g.DrawArc(pen, 4, 9, 8, 9, 90, 180); g.DrawArc(pen, 7, 5, 10, 10, 185, 150); g.DrawArc(pen, 13, 9.5f, 8, 8.5f, 270, 180); L(8, 18, 17, 18); break;
            case "calendar": Box(3.5f, 5, 17, 15.5f, 3); L(3.5f, 10, 20.5f, 10); L(8, 3, 8, 6.5f); L(16, 3, 16, 6.5f); Dot(8, 14.5f); Dot(12, 14.5f); Dot(16, 14.5f); break;
            case "tasks": L(3.5f, 6.5f, 5.3f, 8.3f, 8.5f, 4.8f); L(12, 6.5f, 20.5f, 6.5f); L(3.5f, 16, 5.3f, 17.8f, 8.5f, 14.3f); L(12, 16, 20.5f, 16); break;
            case "news": Box(3, 5, 18, 14.5f, 2.5f); Box(6.2f, 8.4f, 5, 4.4f, 0.8f); L(14.4f, 9, 17.8f, 9); L(14.4f, 12.4f, 17.8f, 12.4f); L(6.4f, 16, 17.8f, 16); break;
            case "ai":
                using (var star = new GraphicsPath())
                {
                    star.AddCurve(new PointF[] { new(11, 3.5f), new(12.7f, 9.3f), new(18.5f, 11.5f) }, 0.3f); star.AddCurve(new PointF[] { new(18.5f, 11.5f), new(12.7f, 13.7f), new(11, 19.5f) }, 0.3f);
                    star.AddCurve(new PointF[] { new(11, 19.5f), new(9.3f, 13.7f), new(3.5f, 11.5f) }, 0.3f); star.AddCurve(new PointF[] { new(3.5f, 11.5f), new(9.3f, 9.3f), new(11, 3.5f) }, 0.3f);
                    g.DrawPath(pen, star);
                }
                L(19, 3.5f, 19, 7.5f); L(17, 5.5f, 21, 5.5f); break;
            case "currency": O(12, 12, 9); g.DrawArc(pen, 9, 7.2f, 6, 4.8f, 330, -240); g.DrawArc(pen, 9, 12, 6, 4.8f, 270, 240); L(12, 5.4f, 12, 7); L(12, 17, 12, 18.6f); break;
            case "notes": L(5, 3.5f, 19, 3.5f, 19, 15, 14, 20.5f, 5, 20.5f, 5, 3.5f); L(14, 20.5f, 14, 15, 19, 15); L(8.5f, 8, 15.5f, 8); L(8.5f, 11.8f, 13, 11.8f); break;
            case "system": L(2.5f, 13, 6.5f, 13, 9, 6, 13, 18.5f, 15.6f, 11, 17, 13, 21.5f, 13); break;
            case "tools": Box(3.5f, 3.5f, 7, 7, 2); Box(13.5f, 3.5f, 7, 7, 2); Box(3.5f, 13.5f, 7, 7, 2); L(17, 13.8f, 17, 20.2f); L(13.8f, 17, 20.2f, 17); break;
            case "analog": O(12, 12, 9); L(12, 6.8f, 12, 12, 15.6f, 14); break;
            case "world": O(12, 12, 9); g.DrawEllipse(pen, 8, 3, 8, 18); L(3.4f, 9, 20.6f, 9); L(3.4f, 15, 20.6f, 15); break;
            case "habits": g.DrawArc(pen, 3, 3, 18, 18, -60, 300); L(8, 11.8f, 11, 14.8f, 19.5f, 5.6f); break;
            case "progress": Box(3, 5.5f, 18, 4.6f, 2.2f); L(5.6f, 7.8f, 14, 7.8f); Box(3, 14, 18, 4.6f, 2.2f); L(5.6f, 16.3f, 9, 16.3f); break;
            case "pomodoro": O(12, 13.5f, 7.6f); L(12, 13.5f, 12, 9.4f); L(9.6f, 2.8f, 14.4f, 2.8f); L(18.4f, 6.2f, 19.8f, 7.6f); break;
            case "quote": for (int i = 0; i < 2; i++) { float x = 3 + i * 10; O(x + 3.6f, 14.4f, 3.4f); g.DrawArc(pen, x + 0.2f, 5.6f, 11, 17, 180, 75); } break;
            default: Box(4, 4, 16, 16, 4); break;
        }
        g.Restore(state);
    }
}
