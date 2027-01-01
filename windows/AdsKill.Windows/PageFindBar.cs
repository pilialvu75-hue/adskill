using Microsoft.Web.WebView2.Core;
using System.Runtime.InteropServices;

namespace AdsKill.Windows;

// Local UI over the native WebView2 Find engine. No DOM access, scripts,
// outgoing search, or saved terms. The owner supplies only the active,
// eligible completed ordinary document.
internal sealed class PageFindBar : UserControl
{
    private readonly Func<CoreWebView2?> _current;
    private readonly TextBox _input = new() {
        PlaceholderText = "Trova nella pagina", AccessibleName = "Testo da trovare nella pagina",
        MaxLength = 512, Dock = DockStyle.Fill
    };
    private readonly Button _search = new() { Text = "Trova", AccessibleName = "Cerca nel documento", AutoSize = true, Enabled = false };
    private readonly Button _previous = new() { Text = "↑", AccessibleName = "Risultato precedente", Width = 32, Enabled = false };
    private readonly Button _next = new() { Text = "↓", AccessibleName = "Risultato successivo", Width = 32, Enabled = false };
    private readonly Button _close = new() { Text = "×", AccessibleName = "Chiudi ricerca nella pagina", Width = 32 };
    private readonly Label _result = new() { Text = "", Width = 145, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private CoreWebView2Find? _find;
    private CoreWebView2? _findCore;
    private string? _findSource, _findTerm;
    private bool _busy;
    private long _epoch;
    internal bool NativeFindAvailable { get; private set; }
    internal string FindCapabilityDetail { get; private set; } = "WebView2 non inizializzato";
    private string _runtimeVersion = "sconosciuta";

    internal PageFindBar(Func<CoreWebView2?> current)
    {
        _current = current;
        Dock = DockStyle.Top; Height = 36; Visible = false;
        AccessibleName = "Trova nella pagina";
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1 };
        for (int i = 0; i < 6; i++)
            row.ColumnStyles.Add(i == 0 ? new ColumnStyle(SizeType.Percent,100) : new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(_input,0,0); row.Controls.Add(_search,1,0); row.Controls.Add(_result,2,0);
        row.Controls.Add(_previous,3,0); row.Controls.Add(_next,4,0); row.Controls.Add(_close,5,0);
        Controls.Add(row);
        _input.TextChanged += (_,_) => { ResetSession(); _search.Enabled = !_busy && _input.TextLength != 0; };
        _search.Click += async (_,_) => await StartAsync();
        _previous.Click += (_,_) => Step(false);
        _next.Click += (_,_) => Step(true);
        _close.Click += (_,_) => HideAndClear();
        _input.KeyDown += async (_, e) => {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; HideAndClear(); }
            else if (e.KeyCode == Keys.Enter) {
                e.SuppressKeyPress = true;
                if (_findTerm == _input.Text && _find is not null) Step(!e.Shift);
                else await StartAsync();
            }
        };
    }

    // Probe the supported native interfaces before exposing an integrated
    // search bar. No find session or document query is started by this check.
    internal void ProbeNativeFind(CoreWebView2 core)
    {
        NativeFindAvailable = false;
        string stage = "runtime";
        try {
            var rawVersion = core.Environment.BrowserVersionString;
            _runtimeVersion = rawVersion.Split(' ',StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "sconosciuta";
            if (Version.TryParse(_runtimeVersion,out var version) && version.Major < 139) {
                FindCapabilityDetail = "WebView2 " + _runtimeVersion + ": ricerca integrata richiede runtime 139 o successivo";
                return;
            }
            stage = "get-find";
            if (core.Find is null) throw new NotImplementedException("Native Find interface unavailable");
            stage = "create-options";
            var options = core.Environment.CreateFindOptions();
            stage = "configure-options";
            ConfigureFindOptions(options);
            NativeFindAvailable = true;
            FindCapabilityDetail = "WebView2 " + _runtimeVersion + ": API ricerca nativa disponibile";
        } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException or ArgumentException) {
            FindCapabilityDetail = FailureDetail(stage,ex);
        }
    }

    private static void ConfigureFindOptions(CoreWebView2FindOptions options)
    {
        options.IsCaseSensitive = false;
        options.ShouldMatchWord = false;
        options.SuppressDefaultFindDialog = true;
        options.ShouldHighlightAllMatches = true;
    }

    private string FailureDetail(string stage,Exception ex) =>
        $"WebView2 {_runtimeVersion}: {stage} 0x{ex.HResult:X8}";

    private void ReportFailure(string stage,Exception ex)
    {
        ResetSession();
        if (!IsDisposed && Visible)
            _result.Text = "Ricerca non disponibile (" + FailureDetail(stage,ex) + ")";
    }

    internal void Open()
    {
        if (!NativeFindAvailable || _current() is null || IsDisposed) return;
        Visible = true;
        _result.Text = "WebView2 " + _runtimeVersion;
        _input.Focus(); _input.SelectAll();
    }

    internal void HideAndClear()
    {
        ResetSession();
        _input.Clear();
        Hide();
    }

    private bool CurrentSession(CoreWebView2 core, string source) =>
        !IsDisposed && Visible && ReferenceEquals(_current(),core) &&
        string.Equals(source,core.Source,StringComparison.Ordinal);

    private async Task StartAsync()
    {
        if (!NativeFindAvailable || _busy || !Visible || _input.TextLength == 0 || _current() is not { } core) return;
        ResetSession();
        var ticket = _epoch;
        var term = _input.Text;
        _busy = true; _search.Enabled = false; _input.ReadOnly = true;
        _result.Text = "Ricerca…";
        string stage = "source";
        try {
            var source = core.Source;
            stage = "get-find";
            var find = core.Find;
            _find = find; _findCore = core; _findSource = source; _findTerm = term;
            stage = "subscribe";
            find.MatchCountChanged += OnFindChanged;
            find.ActiveMatchIndexChanged += OnFindChanged;
            stage = "create-options";
            var options = core.Environment.CreateFindOptions();
            stage = "configure-options";
            options.FindTerm = term;
            ConfigureFindOptions(options);
            stage = "start";
            await find.StartAsync(options);
            stage = "verify-document";
            if (ticket != _epoch || !CurrentSession(core,source)) {
                // No newer host session can start while this one is busy.
                // Retire stale native highlights even if Stop happened before
                // the asynchronous start completed.
                try { find.Stop(); } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException) { }
                return;
            }
        } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException or ArgumentException) {
            if (ticket == _epoch && !IsDisposed && Visible) ReportFailure(stage,ex);
        } finally {
            _busy = false;
            if (!IsDisposed) {
                _input.ReadOnly = false;
                _search.Enabled = _input.TextLength != 0;
                RefreshResults();
            }
        }
    }

    private void OnFindChanged(object? sender, object args)
    {
        if (ReferenceEquals(sender,_find)) RefreshResults();
    }

    private void RefreshResults()
    {
        if (_busy || _find is not { } find || _findCore is not { } core ||
            _findSource is not { } source) return;
        try {
            if (!CurrentSession(core,source) || _findTerm != _input.Text) { ResetSession(); return; }
            var count = find.MatchCount;
            var index = Math.Clamp(find.ActiveMatchIndex,0,count);
            _result.Text = $"Risultati: {index}/{count}";
            _next.Enabled = _previous.Enabled = count > 0;
        } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException) {
            ReportFailure("read-count",ex);
        }
    }

    private void Step(bool forward)
    {
        if (_busy || _find is not { } find || _findCore is not { } core ||
            _findSource is not { } source) return;
        try {
            if (!CurrentSession(core,source) || _findTerm != _input.Text) { ResetSession(); return; }
            if (find.MatchCount <= 0) return;
            if (forward) find.FindNext(); else find.FindPrevious();
            RefreshResults();
        } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException) {
            ReportFailure("step",ex);
        }
    }

    private void ResetSession()
    {
        _epoch++;
        var previous = _find;
        _find = null; _findCore = null; _findSource = _findTerm = null;
        if (previous is not null) {
            try {
                previous.MatchCountChanged -= OnFindChanged;
                previous.ActiveMatchIndexChanged -= OnFindChanged;
                previous.Stop();
            } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException) { }
        }
        if (!IsDisposed) {
            _result.Text = "";
            _previous.Enabled = _next.Enabled = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ResetSession();
        base.Dispose(disposing);
    }
}
