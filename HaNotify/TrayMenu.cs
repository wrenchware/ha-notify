using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace HaNotify;

// Shows the tray icon's menu as a real WinUI MenuFlyout, so it matches WinUI menus: theme, rounded corners, acrylic, animation.
// A flyout needs a XAML root, so a host window moves to the cursor and the flyout opens as its own popup window beside a
// 1-pixel anchor there. Windows won't size the host below 136x39, so it is fully transparent and click-through: it only
// holds the foreground, which the menu needs to close when the user clicks elsewhere. Cloaking it instead hides the popup too.
internal sealed class TrayMenu : IDisposable
{
    private readonly Window host = new();
    private readonly Border anchor = new() { Width = 1, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly MenuFlyout flyout = new() { ShouldConstrainToRootBounds = false };
    private FlyoutPlacementMode placement;

    public TrayMenu(params (string Text, Action Invoke)[] items)
    {
        foreach (var (text, invoke) in items)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => invoke();
            flyout.Items.Add(item);
        }
        host.Content = new Grid { Children = { anchor } };
        var presenter = OverlappedPresenter.CreateForContextMenu();
        // The popup belongs to the host, so it stacks where the host does; on top, like other menus.
        presenter.IsAlwaysOnTop = true;
        host.AppWindow.SetPresenter(presenter);
        host.AppWindow.IsShownInSwitchers = false;
        var window = Win32Interop.GetWindowFromWindowId(host.AppWindow.Id);
        SetWindowLongPtr(window, GWL_EXSTYLE, GetWindowLongPtr(window, GWL_EXSTYLE) | WS_EX_LAYERED | WS_EX_TRANSPARENT);
        SetLayeredWindowAttributes(window, 0, 0, LWA_ALPHA);
        flyout.Closed += (_, _) => host.AppWindow.Hide();
        // The flyout closes on its own for clicks inside the app; this covers clicks on the desktop or other apps.
        host.Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated) flyout.Hide(); };
    }

    public void Show()
    {
        GetCursorPos(out var cursor);
        var screen = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).OuterBounds;
        var above = cursor.Y >= screen.Y + screen.Height / 2;
        placement = above ? FlyoutPlacementMode.TopEdgeAlignedLeft : FlyoutPlacementMode.BottomEdgeAlignedLeft;
        // Open beside the taskbar, not over it, as Windows' own tray menus do. The flyout keeps only to the screen, and the work
        // area doesn't exclude an auto-hidden taskbar, so ask the taskbar where it is.
        var y = cursor.Y;
        var bar = new AppBarData { cbSize = Marshal.SizeOf<AppBarData>() };
        if (SHAppBarMessage(ABM_GETTASKBARPOS, ref bar) != 0
            && cursor.X >= bar.rc.X && cursor.X < bar.rc.Right && cursor.Y >= bar.rc.Y && cursor.Y < bar.rc.Bottom)
            y = above ? bar.rc.Y : bar.rc.Bottom;
        host.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(cursor.X, y, 1, 1));
        host.Activate();
        SetForegroundWindow(Win32Interop.GetWindowFromWindowId(host.AppWindow.Id));
        if (anchor.IsLoaded) Open();
        else
        {
            RoutedEventHandler? once = null;
            once = (_, _) => { anchor.Loaded -= once; Open(); };
            anchor.Loaded += once;
        }
    }

    public void Dispose() => host.Close();

    private void Open() => flyout.ShowAt(anchor, new FlyoutShowOptions { Placement = placement });

    private const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, LWA_ALPHA = 2, ABM_GETTASKBARPOS = 5;
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int X, Y, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct AppBarData { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public Rect rc; public IntPtr lParam; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtr(IntPtr window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    [DllImport("shell32.dll")] private static extern nuint SHAppBarMessage(uint message, ref AppBarData data);
}
