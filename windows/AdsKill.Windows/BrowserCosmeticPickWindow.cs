using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace AdsKill.Windows;

// An owned modal input target. No screenshot, click-through or page injection.
// Cancellation never re-enables the owner while a pointer press is outstanding.
internal sealed class BrowserCosmeticPickWindow : Form
{
    internal sealed record PointFraction(double X,double Y);
    private readonly System.Windows.Forms.Timer _settle=new(){Interval=40};
    private readonly Rectangle _expectedBounds;
    private readonly Func<bool> _geometryCurrent;
    private readonly int _settleMilliseconds=Math.Clamp(SystemInformation.DoubleClickTime+150,500,5150);
    private Point? _down;
    private PointFraction? _selected;
    private long? _releasedAt;
    private bool _cancelled,_finishAllowed;
    internal PointFraction? Selected=>DialogResult==DialogResult.OK&&!_cancelled?_selected:null;

    internal BrowserCosmeticPickWindow(Rectangle bounds,Func<bool> geometryCurrent)
    {
        _expectedBounds=bounds;
        _geometryCurrent=geometryCurrent;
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
        _settle.Tick+=(_,_)=>CheckRelease();
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    // GetKeyState-based framework values can become stale when focus moves to
    // another thread. Check only the five physical pointer buttons globally;
    // never install a keyboard/mouse hook or collect pointer coordinates here.
    private static readonly int[] PointerButtons=[1,2,4,5,6];
    private static bool PointerHeld()=>PointerButtons.Any(key=>(GetAsyncKeyState(key)&unchecked((short)0x8000))!=0);

    private bool GeometryCurrent()
    {
        try{return Bounds==_expectedBounds&&_geometryCurrent();}
        catch{return false;}
    }
    internal void Revoke()
    {
        if(_finishAllowed||_cancelled)return;
        _cancelled=true;_selected=null;_down=null;_releasedAt=null;
        if(Visible)_settle.Start();
    }
    private void CheckRelease()
    {
        if(_finishAllowed)return;
        if(!GeometryCurrent())Revoke();
        if(PointerHeld()){_releasedAt=null;return;}
        // Lost a press without the matching MouseUp: cancel, never select.
        if(_down is not null)Revoke();
        if(!_cancelled&&_selected is null)return;
        _releasedAt??=Environment.TickCount64;
        if(Environment.TickCount64-_releasedAt.Value<_settleMilliseconds)return;
        // Check the physical state again immediately before enabling the owner.
        if(PointerHeld()){_releasedAt=null;return;}
        if(!GeometryCurrent())Revoke();
        _finishAllowed=true;
        _settle.Stop();
        Capture=false;
        DialogResult=_cancelled?DialogResult.Cancel:DialogResult.OK;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if(!GeometryCurrent())Revoke();
        _settle.Start();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _releasedAt=null;
        if(_finishAllowed)return;
        if(_cancelled)return;
        if(!GeometryCurrent()){Revoke();return;}
        if(_selected is not null||_down is not null){
            // A second real press is never another selection. Retain capture
            // while active, cancel, and wait for every release plus settle.
            if(ContainsFocus||ActiveForm==this)Capture=true;
            Revoke();return;
        }
        if(e.Button!=MouseButtons.Left||!ClientRectangle.Contains(e.Location)){Revoke();return;}
        _down=e.Location;
        Capture=true;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _releasedAt=null;
        if(_finishAllowed||_cancelled)return;
        if(e.Button!=MouseButtons.Left||_down is not { } down){Revoke();return;}
        _down=null;
        if(PointerHeld()||!GeometryCurrent()||
           !ClientRectangle.Contains(e.Location)||ClientSize.Width<=0||ClientSize.Height<=0||
           Math.Abs(e.X-down.X)>8||Math.Abs(e.Y-down.Y)>8){Revoke();return;}
        _selected=new((e.X+0.5)/ClientSize.Width,(e.Y+0.5)/ClientSize.Height);
        Capture=false;
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        Revoke();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // WM_CAPTURECHANGED: never attempt to regain capture in this event.
        // Our ordinary release after MouseUp is not an interrupted press.
        if(!_finishAllowed&&!Capture&&PointerHeld())Revoke();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Escape){e.Handled=true;e.SuppressKeyPress=true;Revoke();return;}
        base.OnKeyDown(e);
    }
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if(Visible&&!_finishAllowed)Revoke();
    }
    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if(Visible&&Bounds!=_expectedBounds)Revoke();
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if(Visible&&Bounds!=_expectedBounds)Revoke();
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if(Visible)Revoke();
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // A genuine application/OS shutdown destroys the underlying document.
        // For ordinary window closure keep the owner disabled until release.
        if(!_finishAllowed&&e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing or CloseReason.ApplicationExitCall or CloseReason.FormOwnerClosing)){
            e.Cancel=true;Revoke();base.OnFormClosing(e);return;
        }
        if(!_finishAllowed){_cancelled=true;_selected=null;}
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
