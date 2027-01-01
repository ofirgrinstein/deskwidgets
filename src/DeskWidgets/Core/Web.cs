using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>The one HTTP client, and the current place, which several widgets share.</summary>
internal sealed class Web
{
    private readonly Func<Config> _config;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string _resolved = "";
    private DateTime _locateAgain;

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string Place { get; private set; } = "";
    /// <summary>Two letters, such as "FR". Empty while it is not known.</summary>
    public string Country { get; private set; } = "";
    public string LatText => Latitude.ToString("0.####", CultureInfo.InvariantCulture);
    public string LonText => Longitude.ToString("0.####", CultureInfo.InvariantCulture);

    public Web(Func<Config> config)
    {
        _config = config;
        // Short idle lifetime so sockets and TLS buffers do not linger between the infrequent fetches.
        _http = new HttpClient(new SocketsHttpHandler { PooledConnectionIdleTimeout = TimeSpan.FromSeconds(5), AutomaticDecompression = DecompressionMethods.All })
        { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DeskWidgets/1.0");
    }

    public Task<Stream> Stream(string url, CancellationToken ct) => _http.GetStreamAsync(url, ct);

    /// <summary>A whole answer, or an error when it takes too long. A plain stream only limits the time until the answer begins.</summary>
    public async Task<Stream> Whole(string url, CancellationToken ct, int seconds = 20, int most = 8 << 20)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var from = await _http.GetStreamAsync(url, limit.Token).ConfigureAwait(false);
        var all = new MemoryStream();
        var part = new byte[32 << 10];
        for (int n; all.Length < most && (n = await from.ReadAsync(part, limit.Token).ConfigureAwait(false)) > 0;) all.Write(part, 0, n);
        all.Position = 0;
        return all;
    }

    public Task<string> Text(string url, CancellationToken ct) => _http.GetStringAsync(url, ct);

    public async Task<JsonDocument> Json(string url, CancellationToken ct)
    {
        using var s = await _http.GetStreamAsync(url, ct).ConfigureAwait(false);
        return await JsonDocument.ParseAsync(s, default, ct).ConfigureAwait(false);
    }

    /// <summary>Look the place up again on the next request, e.g. after sleep.</summary>
    public void ForgetPlace() => _locateAgain = default;

    /// <summary>Makes sure the place is known. The second caller waits for the first.</summary>
    public async Task Locate(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { await LocateCore(ct).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    /// <summary>The country of the place. When it cannot be found, the region that Windows is set to.</summary>
    public async Task<string> FindCountry(CancellationToken ct)
    {
        try
        {
            await Locate(ct).ConfigureAwait(false);
            // Coordinates written in the settings come without a country.
            if (Country.Length == 0) await Describe(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { Log.Write("country: " + ex.GetBaseException().Message); }
        return Country.Length == 2 ? Country : RegionInfo.CurrentRegion.TwoLetterISORegionName;
    }

    private async Task LocateCore(CancellationToken ct)
    {
        var cfg = _config();
        string wanted = cfg.City + "|" + cfg.Latitude + "|" + cfg.Longitude + "|" + Lang.Code;
        if (cfg.City.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            // Follow a laptop, but do not ask more than once every few hours.
            if (_resolved == wanted && DateTime.UtcNow < _locateAgain) return;
            try
            {
                if (!await LocateByWindows(ct).ConfigureAwait(false)) await LocateByIp(ct).ConfigureAwait(false);
                _resolved = wanted;
                _locateAgain = DateTime.UtcNow + TimeSpan.FromHours(3);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && Place.Length > 0) { Log.Write("location: " + ex.Message); }
            return;
        }
        if (_resolved == wanted) return;
        if (cfg.Latitude is { } la && cfg.Longitude is { } lo) { Latitude = la; Longitude = lo; Place = cfg.City; Country = ""; _resolved = wanted; return; }
        using var doc = await Json(Geocode(cfg.City), ct).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("results", out var res) || res.GetArrayLength() == 0) throw new InvalidOperationException("city not found");
        Latitude = res[0].GetProperty("latitude").GetDouble();
        Longitude = res[0].GetProperty("longitude").GetDouble();
        Place = res[0].GetProperty("name").GetString() ?? cfg.City;
        Country = Config.Str(res[0], "country_code");
        _resolved = wanted;
    }

    private static string Geocode(string city) => "https://geocoding-api.open-meteo.com/v1/search?count=1&format=json&language=" + Lang.Code + "&name=" + Uri.EscapeDataString(city);

    /// <summary>
    /// The location service of Windows or of the Mac, through a short helper process. The position is rounded to about 1 km before any
    /// service sees it: plenty for a forecast and for sunset times. Returns false when location is off.
    /// </summary>
    private async Task<bool> LocateByWindows(CancellationToken ct)
    {
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) || Environment.ProcessPath is not { } exe) return false;
        using var helper = Process.Start(new ProcessStartInfo(exe, "--locate") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
        if (helper == null) return false;
        string output;
        // The first run may wait on Windows' consent prompt; the forecast should not wait with it.
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            output = await helper.StandardOutput.ReadToEndAsync(wait.Token).ConfigureAwait(false);
            await helper.WaitForExitAsync(wait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { helper.Kill(); } catch (InvalidOperationException) { /* Already gone. */ }
            ct.ThrowIfCancellationRequested();
            return false;
        }
        var parts = output.Trim().Split(',');
        if (helper.ExitCode != 0 || parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon)) return false;

        Latitude = Math.Round(lat, 2);
        Longitude = Math.Round(lon, 2);
        string name = "";
        Country = "";
        try { name = await Describe(ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write("place name: " + ex.Message); }
        Place = name.Length > 0 ? name : Lang.T("Current location");
        return true;
    }

    /// <summary>Finds the country of the coordinates, and returns the name of the town.</summary>
    private async Task<string> Describe(CancellationToken ct)
    {
        using var doc = await Json($"https://api.bigdatacloud.net/data/reverse-geocode-client?latitude={LatText}&longitude={LonText}&localityLanguage={Lang.Code}", ct).ConfigureAwait(false);
        Country = Config.Str(doc.RootElement, "countryCode");
        string name = Config.Str(doc.RootElement, "city");
        return name.Length > 0 ? name : Config.Str(doc.RootElement, "locality");
    }

    /// <summary>Fallback: rough position from the public IP. A VPN moves the result to the VPN's exit point.</summary>
    private async Task LocateByIp(CancellationToken ct)
    {
        using var ip = await Json("https://ipwho.is/?fields=success,message,city,country_code,latitude,longitude", ct).ConfigureAwait(false);
        var r = ip.RootElement;
        if (!r.GetProperty("success").GetBoolean()) throw new InvalidOperationException("ip location refused");
        Latitude = Math.Round(r.GetProperty("latitude").GetDouble(), 2);
        Longitude = Math.Round(r.GetProperty("longitude").GetDouble(), 2);
        Place = Config.Str(r, "city");
        Country = Config.Str(r, "country_code");
        try
        {
            // Only for the translated name of the city; the coordinates stay as they are.
            using var geo = await Json(Geocode(Place), ct).ConfigureAwait(false);
            if (geo.RootElement.TryGetProperty("results", out var res) && res.GetArrayLength() > 0) Place = res[0].GetProperty("name").GetString() ?? Place;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write("place name: " + ex.Message); }
    }
}
