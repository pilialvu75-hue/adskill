using AdsKill.Windows;
void Verify(bool result,string reason)
{
    if(!result)throw new InvalidOperationException(reason);
    Console.WriteLine("PASS: "+reason);
}
const string origin="https://manhuaplus.com";
var rule=new BrowserCosmeticPanels.Rule("adskeeper","DIV","868490");
Verify(BrowserCosmeticPanels.EligibleOrigin(origin+"/read/954")==origin,"public reader path");
foreach(var address in new[]{origin+"/login",origin+"/account",origin+"/checkout",origin+"/privacy",origin+"/read/954?token=private",origin+"/read/954#x",origin+"/read/../read/954","https://example.net/read/954","http://manhuaplus.com/read/954","https://user@manhuaplus.com/read/954"})
    Verify(BrowserCosmeticPanels.EligibleOrigin(address) is null,"no protected/unrelated/noncanonical address");
Verify(BrowserCosmeticPanels.Valid(rule),"exact public vendor marker");
Verify(!BrowserCosmeticPanels.Valid(rule with{Slot="868490x"})&&!BrowserCosmeticPanels.Valid(rule with{Tag="IFRAME"})&&!BrowserCosmeticPanels.Valid(rule with{Kind="unknown"}),"reject malformed slot/frame/kind");
Verify(BrowserCosmeticPanels.Parse("""{"status":"hidden","rule":{"kind":"adskeeper","tag":"DIV","slot":"868490"}}""")?.Rule==rule,"bounded typed receipt");
Verify(BrowserCosmeticPanels.Parse("""{"status":"hidden","rule":{"kind":"adskeeper","tag":"DIV","slot":"../private"}}""") is null,"malformed receipt");
Verify(BrowserCosmeticPanels.Parse("""{"status":"none","rule":{"kind":"adskeeper","tag":"DIV","slot":"868490"}}""") is null,"unexpected rule on refusal");
var root=Path.Combine(Path.GetTempPath(),"adskill-cosmetic-"+Guid.NewGuid().ToString("N"));
try {
    var file=Path.Combine(root,"memory.txt");
    var store=new BrowserCosmeticPanels.Store(file);
    Verify(store.Get(origin) is null,"memory absent by default");
    Verify(!store.Set("https://example.net",rule),"foreign origin denied");
    Verify(store.Set(origin,rule),"explicit remember");
    Verify(File.ReadAllLines(file).SequenceEqual(new[]{origin+"|adskeeper|DIV|868490"}),"only exact origin and numeric public widget identity stored");
    Verify(new BrowserCosmeticPanels.Store(file).Get(origin)==rule,"fresh store recalls persisted rule");
    Verify(store.Get("https://www.manhuaplus.com") is null,"distinct origin does not inherit");
    Verify(store.Set("https://www.manhuaplus.com",rule with{Slot="7"}),"second exact site origin");
    Verify(store.Set(origin,null)&&store.Get(origin) is null,"forget removes exact origin");
    Verify(store.Get("https://www.manhuaplus.com")?.Slot=="7","forget does not erase another origin");
    File.WriteAllText(file,"unexpected");
    Verify(store.Get(origin) is null,"malformed storage fail closed");
}finally{if(Directory.Exists(root))Directory.Delete(root,true);}
