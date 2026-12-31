using System;
using System.Runtime.InteropServices;

namespace DeskWidgets;

/// <summary>
/// Helper run (--dnd on|off): changes Do Not Disturb through the shell's own settings object and reports whether
/// Windows really is in that state afterwards. The interface is undocumented, so it runs in its own process:
/// if a Windows update changes it, only this helper fails, and the button opens the Settings page instead.
/// </summary>
internal static class DndSwitch
{
    private const string Off = "Microsoft.QuietHoursProfile.Unrestricted", On = "Microsoft.QuietHoursProfile.PriorityOnly";

    [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IQuietHoursSettings
    {
        [PreserveSig] int GetUserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int SetUserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] string id);
    }

    public static int Run(bool on)
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"), true)!;
            var settings = (IQuietHoursSettings)Activator.CreateInstance(type)!;
            int set = settings.SetUserSelectedProfile(on ? On : Off);
            if (set != 0) { Console.Error.WriteLine($"set 0x{set:X}"); return 2; }
            int get = settings.GetUserSelectedProfile(out string now);
            if (get != 0) { Console.Error.WriteLine($"get 0x{get:X}"); return 3; }
            return now == (on ? On : Off) ? 0 : 4;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException or TypeLoadException)
        {
            Console.Error.WriteLine(ex.GetType().Name);
            return 5;
        }
    }
}
