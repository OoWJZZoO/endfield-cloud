using System.Text.RegularExpressions;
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
    private const string DefaultTitle = "云·终末地";

    // Set ENDFIELD_DEBUG_PORT to expose the Chrome DevTools Protocol for diagnostics.
    private const string DebugPortEnv = "ENDFIELD_DEBUG_PORT";

    // The cloud client keeps a hidden <input id="wl_virtual_input"> focused during PC play to receive IME text.
    // With a Chinese IME in Chinese mode that swallows letter keys (WASD, skills) as pinyin.
    // Chromium disables the IME for password fields, so this guard keeps that input type="password"
    // (keys pass straight through) until Chinese typing is switched on with F9.
    private const string ImeGuardScript = """
        (() => {
          const ID = 'wl_virtual_input';
          let chinese = false;
          const apply = (el) => {
            const want = chinese ? 'text' : 'password';
            if (el.type !== want) { el.type = want; }
            el.autocomplete = 'off';
          };
          const sweep = () => { const el = document.getElementById(ID); if (el) { apply(el); } };
          new MutationObserver(sweep).observe(document, { childList: true, subtree: true });
          document.addEventListener('focusin', (e) => { if (e.target && e.target.id === ID) { apply(e.target); } }, true);
          window.__endfieldToggleIme = () => { chinese = !chinese; sweep(); return chinese ? 'on' : 'off'; };
        })();
        """;

    // The cloud client saves in-game photos with <a download="CloudShareEvent_ENDFIELD_SHARE_<unix seconds>.png">,
    // while the local PC client names the same photos ENDFIELD_SHARE_<unix seconds>.png in Pictures\ENDFIELD.
    private static readonly Regex CloudSharePhoto = new(
        @"^CloudShareEvent_(?<stem>ENDFIELD_SHARE_\d+)(?: \(\d+\))?(?<ext>\.[A-Za-z0-9]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly string _url;
    private readonly bool _debug;

    private CoreWebView2Controller? _controller;
    private bool _fullscreen;
    private FormWindowState _restoreState;
    private Rectangle _restoreBounds;
    private string _docTitle = DefaultTitle;
    private bool _chineseInput;

    public MainForm(string[] args)
    {
        _url = args.Length > 0 && Uri.TryCreate(args[0], UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
            ? args[0]
            : DefaultUrl;
        _debug = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(DebugPortEnv));

        Text = DefaultTitle;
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
        s.IsGeneralAutofillEnabled = false;           // the guarded password-type input must not
        s.IsPasswordAutosaveEnabled = false;          // trigger any password-manager popups
        s.AreDevToolsEnabled = _debug;

        await core.AddScriptToExecuteOnDocumentCreatedAsync(ImeGuardScript);

        core.ContainsFullScreenElementChanged += (_, _) => SetFullscreen(core.ContainsFullScreenElement);
        core.DownloadStarting += OnDownloadStarting;
        core.PermissionRequested += OnPermissionRequested;
        core.ContentLoading += (_, _) =>
        {
            _chineseInput = false; // the guard script starts every new document in English mode
            UpdateTitle();
        };
        core.DocumentTitleChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(core.DocumentTitle))
            {
                _docTitle = core.DocumentTitle;
                UpdateTitle();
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

    /// <summary>
    /// In-game photos go silently to Pictures\ENDFIELD under the local client's naming scheme.
    /// Any other download keeps the default behaviour (default folder and download flyout).
    /// </summary>
    private static void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var m = CloudSharePhoto.Match(Path.GetFileName(e.ResultFilePath));
        if (!m.Success)
        {
            return;
        }

        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ENDFIELD");
        Directory.CreateDirectory(dir);

        string stem = m.Groups["stem"].Value;
        string ext = m.Groups["ext"].Value.ToLowerInvariant();
        string path = Path.Combine(dir, stem + ext);
        for (int n = 1; File.Exists(path); n++)
        {
            path = Path.Combine(dir, $"{stem} ({n}){ext}");
        }

        e.ResultFilePath = path;
        e.Handled = true; // suppress the download flyout so nothing covers the game view
    }

    /// <summary>
    /// Two prompts the cloud game triggers that only get in the way of playing, so they are pre-approved
    /// for the game's own site (hypergryph.com) and nothing else; every other request keeps the default behaviour:
    /// <list type="bullet">
    /// <item>ClipboardRead: the web client syncs the local clipboard to the cloud game (for pasting in-game).</item>
    /// <item>MultipleAutomaticDownloads: "download multiple files? Block / Allow" appears when a second photo is
    /// saved without a fresh user interaction in between, and "block" silently loses the photo.</item>
    /// </list>
    /// </summary>
    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (e.PermissionKind is not (CoreWebView2PermissionKind.ClipboardRead
                                     or CoreWebView2PermissionKind.MultipleAutomaticDownloads))
        {
            return;
        }

        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
            (uri.Host.Equals("hypergryph.com", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.EndsWith(".hypergryph.com", StringComparison.OrdinalIgnoreCase)))
        {
            e.State = CoreWebView2PermissionState.Allow;
        }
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
        var key = (Keys)(int)e.VirtualKey;
        if (key is not (Keys.F11 or Keys.F9))
        {
            return;
        }

        e.Handled = true; // these two keys belong to the host; the game never sees them

        bool pressed = e.KeyEventKind is CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown;
        if (!pressed || e.PhysicalKeyStatus.WasKeyDown != 0)
        {
            return; // ignore key-up and auto-repeat
        }

        if (key == Keys.F11)
        {
            SetFullscreen(!_fullscreen);
        }
        else
        {
            _ = ToggleChineseInputAsync();
        }
    }

    /// <summary>F9: switch the game's hidden text input between English-only (default) and IME-enabled.</summary>
    private async Task ToggleChineseInputAsync()
    {
        if (_controller?.CoreWebView2 is not { } core)
        {
            return;
        }

        string result = await core.ExecuteScriptAsync(
            "window.__endfieldToggleIme ? window.__endfieldToggleIme() : 'off'");
        _chineseInput = result.Contains("on", StringComparison.Ordinal);
        UpdateTitle();
    }

    private void UpdateTitle() => Text = _chineseInput ? $"{_docTitle} [中文输入]" : _docTitle;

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
