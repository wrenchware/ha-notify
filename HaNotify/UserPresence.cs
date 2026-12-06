using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace HaNotify;

// Windows holds banners that arrive while nobody is at the PC and plays them all when the user returns.
// The app asks this before showing a toast, and sends toasts that arrive while the user is away to Notification Center only.
// A hidden window receives the lock and display events, so it must be created on the UI thread, which pumps messages.
internal sealed class UserPresence : Forms.NativeWindow, IDisposable
{
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(5);
    private static Guid displayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47"); // GUID_CONSOLE_DISPLAY_STATE
    private const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013, WM_WTSSESSION_CHANGE = 0x02B1;
    private const int WTS_SESSION_LOCK = 7, WTS_SESSION_UNLOCK = 8;
    private readonly IntPtr powerNotification;
    private bool locked;
    private bool displayOff;

    public UserPresence()
    {
        CreateHandle(new Forms.CreateParams());
        WTSRegisterSessionNotification(Handle, 0);
        // Windows sends the current display state straight away.
        powerNotification = RegisterPowerSettingNotification(Handle, ref displayState, 0);
    }

    public bool IsAway => locked || displayOff || IdleTime() >= IdleLimit;

    protected override void WndProc(ref Forms.Message m)
    {
        if (m.Msg == WM_WTSSESSION_CHANGE)
        {
            if ((int)m.WParam == WTS_SESSION_LOCK) locked = true;
            else if ((int)m.WParam == WTS_SESSION_UNLOCK) locked = false;
        }
        else if (m.Msg == WM_POWERBROADCAST && (int)m.WParam == PBT_POWERSETTINGCHANGE)
        {
            var setting = Marshal.PtrToStructure<PowerSetting>(m.LParam);
            // 0 off, 1 on, 2 dimmed. A dimmed screen is still readable.
            if (setting.PowerSettingGuid == displayState) displayOff = setting.Data == 0;
        }
        base.WndProc(ref m);
    }

    private static TimeSpan IdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        if (powerNotification != IntPtr.Zero) UnregisterPowerSettingNotification(powerNotification);
        WTSUnRegisterSessionNotification(Handle);
        DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerSetting { public Guid PowerSettingGuid; public uint DataLength; public byte Data; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("user32.dll")] private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, int flags);
    [DllImport("user32.dll")] private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    [DllImport("wtsapi32.dll")] private static extern bool WTSRegisterSessionNotification(IntPtr window, int flags);
    [DllImport("wtsapi32.dll")] private static extern bool WTSUnRegisterSessionNotification(IntPtr window);
}
