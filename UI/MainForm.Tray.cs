using System.Reflection;
using System.Runtime.InteropServices;

namespace ZomboidManager;

/// <summary>Notification-area icon, closing to the tray, and Windows notifications.</summary>
public partial class MainForm
{
    /// <summary>Set by a second start of the app to bring this window to the front.</summary>
    public const string ShowWindowEventName = @"Local\ZomboidManager.Show";

    private NotifyIcon? _trayIcon;
    private EventWaitHandle? _showWindowEvent;
    private RegisteredWaitHandle? _showWindowWait;
    private bool _startHidden;
    private bool _exitRequested;
    private bool _startupUpdatePromptDeferred;

    private void InitializeTray()
    {
        var menu = new ContextMenuStrip();
        ToolStripItem open = menu.Items.Add(string.Empty, null, (_, _) => ShowFromTray());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add(new ToolStripSeparator());
        ToolStripItem exit = menu.Items.Add(string.Empty, null, (_, _) => ExitFromTray());
        menu.Opening += (_, _) =>
        {
            open.Text = Ui("tray.open");
            exit.Text = Ui("tray.exit");
        };
        // An empty menu item would keep the menu from opening the first time.
        open.Text = Ui("tray.open");
        exit.Text = Ui("tray.exit");

        _trayIcon = new NotifyIcon
        {
            Icon = Icon,
            Text = "Zomboid Manager",
            ContextMenuStrip = menu
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowFromTray();
        };
        _trayIcon.BalloonTipClicked += (_, _) => ShowFromTray();
        ApplyTrayIconVisibility();

        _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
        _showWindowWait = ThreadPool.RegisterWaitForSingleObject(
            _showWindowEvent,
            (_, _) =>
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke(ShowFromTray);
                }
                catch
                {
                    // ignore shutdown races
                }
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    private void ApplyTrayIconVisibility()
    {
        if (_trayIcon is not null)
            _trayIcon.Visible = _config.CloseToTray || _config.WindowsNotifications || !Visible;
    }

    /// <summary>With Windows autostart the window stays hidden until it is opened from the tray.</summary>
    protected override void SetVisibleCore(bool value)
    {
        if (value && _startHidden)
        {
            _startHidden = false;
            if (!IsHandleCreated)
                CreateHandle();
            value = false;
        }

        base.SetVisibleCore(value);
    }

    private void ShowFromTray()
    {
        if (IsDisposed)
            return;

        Show();
        if (WindowState == FormWindowState.Minimized)
            ShowWindow(Handle, SwRestore);
        Activate();
        SetForegroundWindow(Handle);

        if (_startupUpdatePromptDeferred)
        {
            _startupUpdatePromptDeferred = false;
            _ = MaybePromptStartupUpdateAsync();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        ApplyTrayIconVisibility();
    }

    private void HideToTray()
    {
        Hide();
        if (_config.TrayHintShown)
            return;

        _config.TrayHintShown = true;
        ConfigManager.Save(_config);
        ShowBalloon(Ui("tray.hintTitle"), Ui("tray.hintBody"));
    }

    private void ExitFromTray()
    {
        _exitRequested = true;
        Close();
    }

    private void DisposeTray()
    {
        _showWindowWait?.Unregister(null);
        _showWindowEvent?.Dispose();
        _trayIcon?.Dispose();
        _trayIcon = null;
    }

    private void NotifyServerOnline()
    {
        if (_config.SoundOnServerOnline)
            NotificationSounds.PlayOnline();
        NotifyWindows(Ui("notify.onlineTitle"), Ui("notify.onlineBody"));
    }

    private void NotifyServerCrashed(string details)
    {
        if (_config.SoundOnServerCrash)
            NotificationSounds.PlayCrash();
        NotifyWindows(Ui("notify.crashTitle"), details, warning: true);
    }

    private void NotifyWindows(string title, string text, bool warning = false)
    {
        if (_config.WindowsNotifications)
            ShowBalloon(title, text, warning);
    }

    private void ShowBalloon(string title, string text, bool warning = false)
    {
        if (_trayIcon is null)
            return;

        try
        {
            if (!TryShowSilentBalloon(_trayIcon, title, text, warning))
                _trayIcon.ShowBalloonTip(10_000, title, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
        catch
        {
            // A notification must never affect server handling.
        }
    }

    /// <summary>
    /// <see cref="NotifyIcon.ShowBalloonTip(int)"/> always plays the Windows sound, which would
    /// overlap the app's own tones. Windows has a flag for that, WinForms does not expose it.
    /// </summary>
    internal static bool TryShowSilentBalloon(NotifyIcon icon, string title, string text, bool warning)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if (typeof(NotifyIcon).GetField("_window", flags)?.GetValue(icon) is not NativeWindow window
            || typeof(NotifyIcon).GetField("_id", flags)?.GetValue(icon) is not { } id
            || window.Handle == IntPtr.Zero)
        {
            return false;
        }

        var data = new NotifyIconData
        {
            Size = Marshal.SizeOf<NotifyIconData>(),
            Window = window.Handle,
            Id = Convert.ToUInt32(id),
            Flags = NifInfo,
            Info = Truncate(text, 255),
            InfoTitle = Truncate(title, 63),
            InfoFlags = (warning ? NiifWarning : NiifInfo) | NiifNoSound
        };
        return Shell_NotifyIcon(NimModify, ref data);
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";

    private const int SwRestore = 9;
    private const uint NimModify = 1;
    private const uint NifInfo = 0x10;
    private const uint NiifInfo = 0x1;
    private const uint NiifWarning = 0x2;
    private const uint NiifNoSound = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;
        public uint InfoFlags;
        public Guid ItemGuid;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
