using Microsoft.Web.WebView2.Core;

namespace EndfieldCloud;

/// <summary>
/// A thin host around WebView2 for the Arknights: Endfield cloud-gaming web client.
/// The page does all streaming/input work; this window only provides a surface,
/// so none of the browser UI (including the "press Esc to exit full screen" bubble) exists.
/// Uses the Core API directly (not the WinForms control) to get full access to the controller.
/// </summary>
internal sealed class MainForm : Form
{
    private const string DefaultUrl = "https://endfield.hypergryph.com/cloud?hg_media=pwa";

    // Set ENDFIELD_DEBUG_PORT to expose the Chrome DevTools Protocol for diagnostics.
    private const string DebugPortEnv = "ENDFIELD_DEBUG_PORT";

    private readonly string _url;
    private readonly bool _debug;

    private CoreWebView2Controller? _controller;
    private bool _fullscreen;
    private FormWindowState _restoreState;
    private Rectangle _restoreBounds;

    public MainForm(string[] args)
    {
        _url = args.Length > 0 && Uri.TryCreate(args[0], UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
            ? args[0]
            : DefaultUrl;
        _debug = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(DebugPortEnv));

        Text = "云·终末地";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.Black;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1280, 720);
        WindowState = FormWindowState.Maximized;

        Load += async (_, _) => await InitializeWebViewAsync();
        Resize += (_, _) => SyncControllerToWindow();
        Activated += (_, _) => _controller?.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }

    private async Task InitializeWebViewAsync()
    {
        string dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EndfieldCloud");

        var options = new CoreWebView2EnvironmentOptions();
        if (Environment.GetEnvironmentVariable(DebugPortEnv) is { Length: > 0 } port)
        {
            options.AdditionalBrowserArguments = $"--remote-debugging-port={port}";
        }

        var env = await CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, dataDir, options);
        _controller = await env.CreateCoreWebView2ControllerAsync(Handle);
        SyncControllerToWindow();

        var core = _controller.CoreWebView2;
        var s = core.Settings;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.AreDefaultContextMenusEnabled = false;      // right click is a game input
        s.AreBrowserAcceleratorKeysEnabled = false;   // no F5/F7/Ctrl+P etc. mid-game
        s.AreDevToolsEnabled = _debug;

        core.ContainsFullScreenElementChanged += (_, _) => SetFullscreen(core.ContainsFullScreenElement);
        core.DocumentTitleChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(core.DocumentTitle))
            {
                Text = core.DocumentTitle;
            }
        };
        core.ProcessFailed += (_, e) =>
        {
            switch (e.ProcessFailedKind)
            {
                case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                    Close();
                    break;
                case CoreWebView2ProcessFailedKind.RenderProcessExited:
                    core.Reload();
                    break;
            }
        };

        _controller.AcceleratorKeyPressed += OnAcceleratorKeyPressed;

        core.Navigate(_url);
        _controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }

    private void SyncControllerToWindow()
    {
        if (_controller is null)
        {
            return;
        }

        _controller.IsVisible = WindowState != FormWindowState.Minimized;
        _controller.Bounds = new Rectangle(Point.Empty, ClientSize);
    }

    private void OnAcceleratorKeyPressed(object? sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
    {
        if (e.VirtualKey == (uint)Keys.F11 &&
            e.KeyEventKind is CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown)
        {
            e.Handled = true;
            SetFullscreen(!_fullscreen);
        }
    }

    private void SetFullscreen(bool on)
    {
        if (on == _fullscreen)
        {
            return;
        }

        SuspendLayout();
        if (on)
        {
            _restoreState = WindowState;
            _restoreBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.FromControl(this).Bounds;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = _restoreBounds;
            WindowState = _restoreState;
        }

        _fullscreen = on;
        ResumeLayout();
        SyncControllerToWindow();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _controller?.Close();
        }

        base.Dispose(disposing);
    }
}
