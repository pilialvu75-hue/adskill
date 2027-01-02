using System.Drawing;
using AdsKill.Windows;

internal static class BrowserTabCloseGeometryTests
{
    internal static void Run(Action<bool,string> verify)
    {
        foreach(int dpi in new[]{96,120,144,192}) {
            int S(int v)=>BrowserTabCloseGeometry.Scale(v,dpi);
            foreach(int logicalWidth in new[]{560,827}) {
                int client=S(logicalWidth-16),plus=S(32),reserve=S(14),gap=S(4);
                foreach(int count in Enumerable.Range(1,8)) {
                    int item=Math.Min(S(164),(client-plus-reserve)/count);
                    var lastRight=S(2)+item*count;
                    var plusBounds=new Rectangle(lastRight+gap,0,plus,S(24));
                    var closeRects=new List<Rectangle>();
                    for(int i=0;i<count;i++) {
                        // Model the selected native tab's small top edge expansion.
                        var tab=new Rectangle(S(2)+i*item,i==count-1?-S(1):S(1),
                            item,S(24)+(i==count-1?S(1):0));
                        var close=BrowserTabCloseGeometry.CloseBounds(tab,client,dpi);
                        var title=BrowserTabCloseGeometry.TitleBounds(tab,close,dpi);
                        closeRects.Add(close);
                        if(close.IsEmpty||close.Left<tab.Left||close.Right>tab.Right||
                            close.Top<Math.Max(0,tab.Top)||close.Bottom>tab.Bottom||
                            close.Right>plusBounds.Left||title.Right>close.Left||
                            title.Width<=0||close.Width<S(14))
                            throw new Exception($"Invalid simulated tab geometry dpi={dpi}, count={count}, index={i}");
                    }
                    verify(closeRects.Distinct().Count()==count &&
                        closeRects.Zip(closeRects.Skip(1)).All(pair=>pair.First.Right<=pair.Second.Left),
                        $"per-tab X geometry simulated {dpi} DPI {logicalWidth}px {count} tabs");
                }
            }
            verify(BrowserTabCloseGeometry.CloseBounds(new Rectangle(-1,0,S(60),S(24)),S(560),dpi).IsEmpty &&
                BrowserTabCloseGeometry.CloseBounds(new Rectangle(S(540),0,S(60),S(24)),S(560),dpi).IsEmpty &&
                BrowserTabCloseGeometry.CloseBounds(new Rectangle(0,0,S(10),S(24)),S(560),dpi).IsEmpty,
                $"clipped/unusable close target hidden at {dpi} DPI");
        }
    }
}
