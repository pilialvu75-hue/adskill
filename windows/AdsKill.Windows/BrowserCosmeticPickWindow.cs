using System.Drawing;
using System.Windows.Forms;

namespace AdsKill.Windows;

// A real owned modal window, confined to WebView bounds. Uniform nonzero
// opacity: no TransparencyKey, WS_EX_TRANSPARENT, screen capture or page
// pointer injection. Owner remains disabled until pointer release settles.
internal sealed class BrowserCosmeticPickWindow : Form
{
    internal sealed record PointFraction(double X,double Y);
    private readonly System.Windows.Forms.Timer _settle=new();
    private Point? _down;
    private PointFraction? _selected;
    internal PointFraction? Selected=>DialogResult==DialogResult.OK?_selected:null;

    internal BrowserCosmeticPickWindow(Rectangle bounds)
    {
        Text="ADS Kill – Seleziona pubblicità";
        AccessibleName="Seleziona l'immagine o il titolo pubblicitario (Esc annulla)";
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        Bounds=bounds;
        BackColor=Color.DarkSlateGray;
        Opacity=0.16;
        Cursor=Cursors.Cross;
        KeyPreview=true;
        _settle.Interval=Math.Clamp(SystemInformation.DoubleClickTime+150,500,1300);
        _settle.Tick+=(_,_)=>{
            if(Control.MouseButtons!=MouseButtons.None)return;
            _settle.Stop();
            if(_selected is not null)DialogResult=DialogResult.OK;
        };
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(_selected is not null){_settle.Stop();return;}
        if(e.Button!=MouseButtons.Left||!ClientRectangle.Contains(e.Location))return;
        _down=e.Location;
        Capture=true;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(_selected is not null){_settle.Start();return;}
        if(e.Button!=MouseButtons.Left||_down is not { } down)return;
        _down=null;
        Capture=false;
        if(!ClientRectangle.Contains(e.Location)||ClientSize.Width<=0||ClientSize.Height<=0||
           Math.Abs(e.X-down.X)>8||Math.Abs(e.Y-down.Y)>8){DialogResult=DialogResult.Cancel;return;}
        _selected=new((e.X+0.5)/ClientSize.Width,(e.Y+0.5)/ClientSize.Height);
        // Keep the entire modal target in place through a double-click interval.
        _settle.Start();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Escape){e.Handled=true;e.SuppressKeyPress=true;DialogResult=DialogResult.Cancel;return;}
        base.OnKeyDown(e);
    }
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if(Visible&&DialogResult==DialogResult.None)DialogResult=DialogResult.Cancel;
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _settle.Stop();
        Capture=false;
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)_settle.Dispose();
        base.Dispose(disposing);
    }
}
