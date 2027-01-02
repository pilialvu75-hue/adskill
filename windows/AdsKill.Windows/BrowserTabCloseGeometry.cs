using System.Drawing;

namespace AdsKill.Windows;

// Pure geometry in device pixels. The caller uses the actual native tab
// rectangles and DPI; a partially hidden/unusable header has no hit target.
internal static class BrowserTabCloseGeometry
{
    internal static int Scale(int value,int dpi) =>
        Math.Max(1,(int)Math.Round(value * (double)dpi / 96.0));

    internal static Rectangle CloseBounds(Rectangle tab,int clientWidth,int dpi)
    {
        if(dpi<=0 || clientWidth<=0 || tab.Width<=0 || tab.Height<=0 ||
            tab.Left<0 || tab.Right>clientWidth || tab.Bottom<=0)return Rectangle.Empty;
        int inset=Scale(3,dpi),top=Math.Max(0,tab.Top);
        int size=Math.Min(Scale(18,dpi),Math.Min(tab.Width-inset*2,tab.Bottom-top-inset*2));
        if(size<Scale(14,dpi))return Rectangle.Empty;
        return new Rectangle(tab.Right-inset-size,top+(tab.Bottom-top-size)/2,size,size);
    }

    internal static Rectangle TitleBounds(Rectangle tab,Rectangle close,int dpi)
    {
        int left=tab.Left+Scale(5,dpi);
        int right=close.IsEmpty ? tab.Right-Scale(4,dpi) : close.Left-Scale(3,dpi);
        int top=Math.Max(0,tab.Top);
        return new Rectangle(left,top,Math.Max(0,right-left),Math.Max(0,tab.Bottom-top));
    }
}
