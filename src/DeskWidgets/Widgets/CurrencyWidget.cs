using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Dollar, euro and pound in the user's currency, from Frankfurter (European Central Bank rates).</summary>
internal sealed class CurrencyWidget : Widget
{
    private volatile List<(string Sign, double Rate)>? _rates;

    public override string Id => "currency";
    public override string Name => Lang.T("Exchange rates");
    public override string About => Lang.T("Dollar, euro or pound in your currency");
    public override int Height => 86;

    private string Target => Cfg.Currency.Equals("auto", StringComparison.OrdinalIgnoreCase) ? RegionInfo.CurrentRegion.ISOCurrencySymbol : Cfg.Currency.ToUpperInvariant();

    public override IEnumerable<Job> Jobs() { yield return new("currency", TimeSpan.FromHours(6), Fetch); }

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name + "  ·  " + Target);
        if (_rates is not { } rates) { c.Loading(y); return; }
        c.Say(string.Join("   ·   ", rates.Select(r => r.Sign + " " + r.Rate.ToString("0.00", CultureInfo.InvariantCulture))), c.F(19), Canvas.Text, c.R.Right, y, c.R.Width);
    }

    private async Task Fetch(CancellationToken ct)
    {
        string target = Target;
        var list = new List<(string, double)>();
        foreach (var (code, sign) in new[] { ("USD", "$"), ("EUR", "€"), ("GBP", "£") })
        {
            if (code == target || list.Count == 2) continue;
            using var doc = await Host.Web.Json($"https://api.frankfurter.dev/v1/latest?base={code}&symbols={Uri.EscapeDataString(target)}", ct).ConfigureAwait(false);
            list.Add((sign, doc.RootElement.GetProperty("rates").GetProperty(target).GetDouble()));
        }
        _rates = list;
    }

    public override void Demo() => _rates = Target == "ILS" ? new() { ("$", 3.45), ("€", 3.98) } : new() { ("$", 1.38), ("€", 1.61) };
}
