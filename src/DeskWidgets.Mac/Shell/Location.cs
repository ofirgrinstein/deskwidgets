using System;
using System.Globalization;
using CoreLocation;
using Foundation;

namespace DeskWidgets;

/// <summary>Asks the Mac once where it is, for the weather (--locate). The first time, the Mac asks the user.</summary>
internal sealed class Location : CLLocationManagerDelegate
{
    private CLLocation? _place;
    private string? _problem;

    public static int Print()
    {
        var found = new Location();
        using var manager = new CLLocationManager { Delegate = found, DesiredAccuracy = CLLocation.AccuracyKilometer };
        if (!Refused(manager)) { manager.RequestWhenInUseAuthorization(); manager.RequestLocation(); }
        var until = DateTime.UtcNow.AddSeconds(24); // Whoever started this waits a second more.
        while (found._place == null && found._problem == null && !Refused(manager) && DateTime.UtcNow < until)
            NSRunLoop.Current.RunUntil(NSRunLoopMode.Default, NSDate.FromTimeIntervalSinceNow(0.2));
        if (found._place is not { } place) { Console.Error.WriteLine(found._problem ?? "no location"); return 1; }
        Console.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{place.Coordinate.Latitude},{place.Coordinate.Longitude}"));
        Console.Out.Flush();
        return 0;
    }

    private static bool Refused(CLLocationManager m) => m.AuthorizationStatus is CLAuthorizationStatus.Denied or CLAuthorizationStatus.Restricted;

    public override void LocationsUpdated(CLLocationManager manager, CLLocation[] locations) { if (locations.Length > 0) _place = locations[^1]; }
    public override void AuthorizationChanged(CLLocationManager manager, CLAuthorizationStatus status) { if (status == CLAuthorizationStatus.Authorized) manager.RequestLocation(); }
    public override void DidChangeAuthorization(CLLocationManager manager) { if (manager.AuthorizationStatus == CLAuthorizationStatus.Authorized) manager.RequestLocation(); }
    public override void Failed(CLLocationManager manager, NSError error)
    {
        // While the question is open the Mac says "not known yet" or "denied": wait for the answer.
        if (manager.AuthorizationStatus == CLAuthorizationStatus.NotDetermined || error.Code == (long)CLError.LocationUnknown) return;
        _problem = error.LocalizedDescription;
    }
}
