using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Runs widget jobs on the thread pool when due. There is no polling thread: Tick() is called from the UI timer.</summary>
internal sealed class Scheduler
{
    private sealed class Entry
    {
        public required Job Job; public required Widget Widget;
        public DateTime Due = DateTime.MinValue; public int Busy, Failures;
    }

    private readonly Dictionary<string, Entry> _entries = new();
    private readonly Action<Widget> _changed;

    public Scheduler(Action<Widget> changed) => _changed = changed;

    /// <summary>Takes the jobs of the widgets on screen. A job that was already known keeps its schedule.</summary>
    public void Use(IEnumerable<Widget> widgets, bool restart)
    {
        lock (_entries)
        {
            var old = new Dictionary<string, Entry>(_entries);
            _entries.Clear();
            foreach (var w in widgets)
                foreach (var job in w.Jobs())
                {
                    string key = w.Id + "/" + job.Name;
                    var entry = new Entry { Job = job, Widget = w };
                    if (!restart && old.TryGetValue(key, out var known)) entry.Due = known.Due;
                    _entries[key] = entry;
                }
        }
    }

    public void ForceAll() { lock (_entries) foreach (var e in _entries.Values) e.Due = DateTime.MinValue; }

    public void Tick()
    {
        var now = DateTime.UtcNow;
        lock (_entries)
            foreach (var e in _entries.Values)
                if (now >= e.Due && Interlocked.CompareExchange(ref e.Busy, 1, 0) == 0) _ = Run(e);
    }

    /// <summary>Runs every job once and waits (for --render).</summary>
    public async Task RunAllOnce()
    {
        List<Entry> list;
        lock (_entries) list = _entries.Values.ToList();
        await Task.WhenAll(list.Select(Run)).ConfigureAwait(false);
    }

    private async Task Run(Entry e)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await Task.Run(() => e.Job.Run(cts.Token)).ConfigureAwait(false);
            e.Due = DateTime.UtcNow + e.Job.Every;
            e.Failures = 0;
            Log.Trace($"job {e.Job.Name} ok in {clock.ElapsedMilliseconds} ms");
            _changed(e.Widget);
        }
        catch (Exception ex)
        {
            // The last good value stays on screen. Network hiccups are usually brief, so retry quickly at first.
            e.Failures++;
            e.Due = DateTime.UtcNow + (e.Failures == 1 ? TimeSpan.FromSeconds(20) : e.Failures == 2 ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5));
            var root = ex.GetBaseException();
            Log.Write($"job {e.Job.Name} failed ({e.Failures}): {root.GetType().Name}: {root.Message}");
        }
        finally { Interlocked.Exchange(ref e.Busy, 0); }
    }
}
