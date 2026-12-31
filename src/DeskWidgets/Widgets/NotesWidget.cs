using System;
using System.IO;
using System.Linq;

namespace DeskWidgets;

/// <summary>The first lines of notes.txt.</summary>
internal sealed class NotesWidget : Widget
{
    private const int Lines = 5;
    private string[] _lines = Array.Empty<string>();
    private DateTime _stamp;

    public override string Id => "notes";
    public override string Name => Lang.T("For today");
    public override string About => Lang.T("The first lines of your note");
    public override int Height => 44 + Lines * 28;

    public override bool Tick()
    {
        try
        {
            var stamp = File.GetLastWriteTimeUtc(Config.NotesPath);
            if (stamp == _stamp) return false;
            _lines = File.ReadLines(Config.NotesPath).Where(l => !string.IsNullOrWhiteSpace(l)).Take(Lines).ToArray();
            _stamp = stamp;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name);
        foreach (var line in _lines) { c.Say(line, c.F(18), Canvas.Text, c.R.Right, y, c.R.Width); y += c.S(28); }
    }

    public override void Demo() => _lines = new[] { Lang.T("Return the library books"), Lang.T("Call the bank"), Lang.T("30 minutes of reading") };
}
