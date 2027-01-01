using System.Collections.Generic;
using System.Runtime.InteropServices;
using AppKit;
using CoreGraphics;
using CoreText;
using Foundation;

namespace System.Drawing
{
    /// <summary>
    /// The system font of the Mac in the weight that was asked for. macOS itself finds the letters of every script.
    /// Lines are as high as with Segoe UI on Windows, so the widgets need no measures of their own here.
    /// </summary>
    public sealed class Font : IDisposable
    {
        private const float LineHeight = 1.33f, Top = 1.079f;

        public float Size { get; }
        public FontStyle Style { get; }
        internal readonly NSFont Face;
        /// <summary>The icon font of Windows.</summary>
        internal readonly bool Symbols;

        public Font(string family, float pixels, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Pixel)
        {
            Size = pixels; Style = style; Symbols = family == "Segoe MDL2 Assets";
            var weight = (style & FontStyle.Bold) != 0 ? NSFontWeight.Bold : family switch
            {
                "Segoe UI Light" => NSFontWeight.Thin, // Drawn large: as fine as the original.
                "Segoe UI Semilight" => NSFontWeight.Light,
                "Segoe UI Semibold" => NSFontWeight.Semibold,
                _ => NSFontWeight.Regular,
            };
            // A font that the user chose in the settings file.
            bool own = !family.StartsWith("Segoe UI", StringComparison.Ordinal) && family is not ("Microsoft YaHei UI" or "Nirmala UI" or "Segoe MDL2 Assets");
            Face = (own ? NSFont.FromFontName(family, pixels) : null) ?? NSFont.SystemFontOfSize(pixels, weight)!;
        }

        public float GetHeight(Graphics? g = null) => Size * LineHeight;
        internal float Baseline => Size * Top;
        internal float Margin => Size / 6;
        public void Dispose() { Face.Dispose(); _look?.Dispose(); _lookRtl?.Dispose(); }

        private NSDictionary? _look, _lookRtl;
        private static readonly NSString FontKey = new("NSFont");

        /// <summary>The font and the direction, as the text system wants them. Made once for all the lines.</summary>
        internal NSDictionary Look(bool rtl)
        {
            ref var look = ref rtl ? ref _lookRtl : ref _look;
            if (look != null) return look;
            using var paragraph = new CTParagraphStyle(new CTParagraphStyleSettings { BaseWritingDirection = rtl ? CTWritingDirection.RightToLeft : CTWritingDirection.LeftToRight });
            var style = new CTStringAttributes { ForegroundColorFromContext = true, ParagraphStyle = paragraph };
            return look = new NSMutableDictionary(style.Dictionary) { [FontKey] = Face };
        }
    }

    /// <summary>Text broken into the lines that fit a box.</summary>
    internal sealed class TextBlock : IDisposable
    {
        public readonly List<(CTLine Line, float Width)> Lines = new();
        public float Width;

        /// <param name="width">Room for the letters, or 0 for one line of any length.</param>
        public TextBlock(string text, Font font, float width, int most, bool rtl, bool wrap, bool shorten)
        {
            using var all = Styled(text, font, rtl);
            if (width <= 0 || !wrap) { Add(new CTLine(all), width, shorten, font, rtl); return; }
            using var setter = new CTTypesetter(all);
            for (int at = 0; at < text.Length && Lines.Count < most;)
            {
                int n = (int)setter.SuggestLineBreak(at, width);
                if (n <= 0) break;
                // The last line takes all that is left, and is shortened.
                bool last = Lines.Count == most - 1 && at + n < text.TrimEnd().Length;
                Add(setter.GetLine(new NSRange(at, last ? text.Length - at : n))!, width, last && shorten, font, rtl);
                at += n;
            }
        }

        private void Add(CTLine line, float width, bool shorten, Font font, bool rtl)
        {
            float w = Measure(line);
            if (shorten && width > 0 && w > width)
            {
                using var mark = Styled("…", font, rtl);
                using var dots = new CTLine(mark);
                if (line.GetTruncatedLine(width, CTLineTruncation.End, dots) is { } shorter) { line.Dispose(); line = shorter; w = Measure(line); }
            }
            Lines.Add((line, w));
            Width = Math.Max(Width, w);
        }

        private static float Measure(CTLine line) => (float)(line.GetTypographicBounds() - line.TrailingWhitespaceWidth);

        private static NSAttributedString Styled(string text, Font font, bool rtl) => new(text, font.Look(rtl));

        public void Dispose() { foreach (var l in Lines) l.Line.Dispose(); }
    }
}
