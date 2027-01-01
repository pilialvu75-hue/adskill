using AdsKill.Windows;
using System.Drawing;

internal static class BrowserChromePaletteTests
{
    private static double Luminance(Color color)
    {
        static double Linear(int value) {
            double channel=value/255d;
            return channel <= .04045 ? channel/12.92 : Math.Pow((channel+.055)/1.055,2.4);
        }
        return .2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
    }
    private static double Contrast(Color a,Color b)
    {
        double x=Luminance(a),y=Luminance(b);
        return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
    }
    internal static void Run(Action<bool,string> verify)
    {
        var system=new BrowserChromePalette(Color.White,Color.Black,Color.White,Color.White,
            Color.WhiteSmoke,Color.Black,Color.WhiteSmoke,Color.WhiteSmoke,Color.Black);
        var high=new BrowserChromePalette(Color.Black,Color.Yellow,Color.Black,Color.Black,
            Color.Navy,Color.White,Color.Navy,Color.Navy,Color.Yellow);
        verify(BrowserChromePalette.Select(false,false,system)==system,
            "light/system-light uses exact OS paired palette");
        verify(BrowserChromePalette.Select(true,true,high)==high&&
               BrowserChromePalette.Select(false,true,high)==high,
            "high contrast always retains exact OS palette, even saved dark");
        var dark=BrowserChromePalette.Select(true,false,system);
        verify(Contrast(dark.FieldBack,dark.FieldText)>=7&&
            Contrast(dark.FieldHover,dark.FieldText)>=7&&Contrast(dark.FieldPressed,dark.FieldText)>=7,
            "dark field text and X contrast at rest, hover and press");
        verify(Contrast(dark.ButtonBack,dark.ButtonText)>=7&&
            Contrast(dark.ButtonHover,dark.ButtonText)>=7&&Contrast(dark.ButtonPressed,dark.ButtonText)>=7&&
            Contrast(dark.Border,dark.ButtonBack)>=3,
            "dark star/+ contrast at rest, hover and press with visible boundary");
    }
}
