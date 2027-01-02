using AdsKill.Windows;
void Verify(bool result,string reason)
{
    if(!result)throw new InvalidOperationException(reason);
    Console.WriteLine("PASS: "+reason);
}
const string origin="https://manhuaplus.com";
var geometry=new BrowserCosmeticPanels.PickGeometry(10,20,800,600,96,1.0);
Verify(geometry.Matches(geometry)&&!geometry.Matches(geometry with{X=11})&&!geometry.Matches(geometry with{Width=801})&&!geometry.Matches(geometry with{Dpi=120})&&!geometry.Matches(geometry with{Zoom=1.25})&&!geometry.Matches(geometry with{Zoom=double.NaN}),"selection snapshot denies bounds, size, DPI and zoom drift");
var rule=new BrowserCosmeticPanels.Rule("adskeeper","DIV","868490");
Verify(BrowserCosmeticPanels.EligibleOrigin(origin+"/read/954")==origin,"public reader path");
foreach(var address in new[]{origin+"/login",origin+"/account",origin+"/checkout",origin+"/privacy",origin+"/read/954?token=private",origin+"/read/954#x",origin+"/read/../read/954","https://example.net/read/954","http://manhuaplus.com/read/954","https://user@manhuaplus.com/read/954"})
    Verify(BrowserCosmeticPanels.EligibleOrigin(address) is null,"no protected/unrelated/noncanonical address");
Verify(BrowserCosmeticPanels.Valid(rule),"exact public vendor marker");
var wrapper=rule with{Kind="adskeeper-wrapper"};
var manual=rule with{Kind="adskeeper-manual"};
var shadow=rule with{Kind="adskeeper-shadow"};
var creative=rule with{Kind="adskeeper-shadow-creative"};
Verify(BrowserCosmeticPanels.Valid(creative)&&creative!=shadow&&BrowserCosmeticPanels.IsManualKind(creative.Kind),"separate creative-only manual type");
Verify(BrowserCosmeticPanels.Parse("""{"status":"obstructed"}""")?.Status=="obstructed"&&BrowserCosmeticPanels.Parse("""{"status":"obstructed","rule":{"kind":"adskeeper-shadow-creative","tag":"DIV","slot":"868490"}}""") is null,"residual obstruction receipt cannot carry learned rule");
Verify(BrowserCosmeticPanels.Valid(wrapper)&&wrapper!=rule&&!BrowserCosmeticPanels.Valid(wrapper with{Tag="SECTION"}),"separate typed wrapper identity");
Verify(!BrowserCosmeticPanels.Valid(rule with{Slot="868490x"})&&!BrowserCosmeticPanels.Valid(rule with{Tag="IFRAME"})&&!BrowserCosmeticPanels.Valid(rule with{Kind="unknown"}),"reject malformed slot/frame/kind");
Verify(BrowserCosmeticPanels.Parse("""{"status":"hidden","rule":{"kind":"adskeeper","tag":"DIV","slot":"868490"}}""")?.Rule==rule,"bounded typed receipt");
Verify(BrowserCosmeticPanels.Parse("""{"status":"hidden","rule":{"kind":"adskeeper","tag":"DIV","slot":"../private"}}""") is null,"malformed receipt");
Verify(BrowserCosmeticPanels.Parse("""{"status":"none","rule":{"kind":"adskeeper","tag":"DIV","slot":"868490"}}""") is null,"unexpected rule on refusal");
const string diagnostic="""{"status":"diagnostic","loader":"query","count":1,"truncated":false,"rows":[{"marker":"widget","tag":"DIV","position":"static","geometry":"bounded","reject":"loader","protection":"frame","numeric":true,"duplicate":false,"ancestors":[{"tag":"DIV","position":"fixed","neutral":true,"children":"one","protection":"frame"}],"wrapper":"topology","manualWrapper":"topology","shadowWrapper":"shadow_topology","shadowMetadata":"not_applicable","creativeWrapper":"shadow_topology","lightShape":"close_marker_init","closeShape":"exact","bootstrapShape":"exact","rootShape":"known_metadata","cardShape":"known_type_w","contextShape":"known_endpoint","anchorShape":"known_vendor","headerShape":"adchoices_marker","cardVisibility":"bounded","localLoaderShape":"absent"}]}""";
var report=BrowserCosmeticPanels.ParseDiagnostic(diagnostic);
Verify(BrowserCosmeticPanels.ParseDiagnostic(diagnostic.Replace("\"creativeWrapper\":\"shadow_topology\"","\"creativeWrapper\":\"card_geometry\"")) is { } geometryReport && BrowserCosmeticPanels.DiagnosticText(geometryReport).Contains("creative=card_geometry"),"bounded creative card geometry diagnostic");
Verify(report is not null,"typed read-only diagnostic");
var detail=BrowserCosmeticPanels.DiagnosticText(report!);
Verify(detail.Contains("loader=query")&&detail.Contains("DIV/static")&&detail.Contains("DIV/fixed")&&detail.Contains("protection=frame")&&detail.Contains("creative=shadow_topology")&&!detail.Contains("https://"),"enum-only native presentation");
foreach(var malicious in new[]{diagnostic.Replace("\"query\"","\"https://private.example/query\""),diagnostic.Replace("\"frame\"","\"private iframe content\""), diagnostic.Replace("\"wrapper\":\"topology\"","\"wrapper\":\"PRIVATE_TEXT\""),
    diagnostic.Replace("\"numeric\":true","\"numeric\":true,\"raw\":\"PRIVATE_TEXT\""),diagnostic.Replace("\"count\":1","\"count\":97"),diagnostic.Replace("\"creativeWrapper\":\"shadow_topology\"","\"creativeWrapper\":\"PRIVATE_TEXT\""),
    diagnostic.Replace("\"count\":1","\"count\":2"),diagnostic.Replace("\"position\":\"fixed\"","\"position\":\"evil\""),
    new string('x',4097)})
    Verify(BrowserCosmeticPanels.ParseDiagnostic(malicious) is null,"malformed diagnostic rejected without rendering raw data");
Verify(BrowserCosmeticPanels.ParseDiagnostic("""{"status":"diagnostic","loader":"multiple","count":96,"truncated":true,"rows":[]}""") is not null,"bounded diagnostic overflow receipt");
var diagnosticRow=diagnostic[(diagnostic.IndexOf("\"rows\":[",StringComparison.Ordinal)+8)..^2];
var diagnosticAncestor=diagnosticRow[(diagnosticRow.IndexOf("\"ancestors\":[",StringComparison.Ordinal)+13)..diagnosticRow.IndexOf("],\"wrapper\"",StringComparison.Ordinal)];
diagnosticRow=diagnosticRow.Replace(diagnosticAncestor,string.Join(",",Enumerable.Repeat(diagnosticAncestor,4)));
var fourRows=diagnostic[..diagnostic.IndexOf("\"rows\":[",StringComparison.Ordinal)].Replace("\"count\":1","\"count\":4")+
    "\"rows\":["+string.Join(",",Enumerable.Repeat(diagnosticRow,4))+"]}";
Verify(fourRows.Length<=4096&&BrowserCosmeticPanels.ParseDiagnostic(fourRows) is { } four && four.Rows.Length==4&&BrowserCosmeticPanels.DiagnosticText(four).Length<=4096,"diagnostic JSON and complete UI receipt remain bounded for four finite rows");

Verify(BrowserCosmeticPanels.Parse(diagnostic) is null,"diagnosis cannot become hide or memory rule");
Verify(detail.Contains("light=close_marker_init; close=exact; bootstrap=exact; local_loader=absent")&&detail.Contains("root=known_metadata; card=known_type_w; context=known_endpoint")&&detail.Contains("anchors=known_vendor; header=adchoices_marker; card_visibility=bounded"),"independent finite loader/shadow structure diagnostic");
foreach(var token in new[]{"close_marker_init","known_metadata","known_type_w","known_endpoint","known_vendor","adchoices_marker","absent"})
    Verify(BrowserCosmeticPanels.ParseDiagnostic(diagnostic.Replace(token,"PRIVATE_RAW_VALUE")) is null,"refuse raw structural diagnostic field");
Verify(BrowserCosmeticPanels.ParseDiagnostic(diagnostic.Replace("\"marker\":\"widget\"","\"marker\":\"labeled\"")) is null,"refuse shadow detail on unrelated marker");
Verify(BrowserCosmeticPanels.ParseDiagnostic(diagnostic.Replace("known_vendor","idealmedia_endpoint")) is { } observed && BrowserCosmeticPanels.DiagnosticText(observed).Contains("anchors=idealmedia_endpoint"),"observed exact endpoint category is diagnostic only");


const string metaPrivate="PRIVATE_TOKEN_ABC";
var metaDiagnostic=diagnostic.Replace("\"shadowWrapper\":\"shadow_topology\",\"shadowMetadata\":\"not_applicable\"","\"shadowWrapper\":\"shadow_metadata\",\"shadowMetadata\":\"style2_class\"");
Verify(BrowserCosmeticPanels.ParseDiagnostic(metaDiagnostic) is { } md && BrowserCosmeticPanels.DiagnosticText(md).Contains("metadata=style2_class"),"bounded metadata subpredicate in local dialog");
foreach(var label in new[]{"style0_tag","style1_attrs","style2_class","script_source_query","script_source_digits_over","script_display","changed"})
    Verify(BrowserCosmeticPanels.ParseDiagnostic(metaDiagnostic.Replace("style2_class",label)) is not null,"finite metadata enum accepted");
foreach(var invalid in new[]{metaDiagnostic.Replace("style2_class",metaPrivate),metaDiagnostic.Replace("style2_class","style3_class"),metaDiagnostic.Replace("style2_class","style2_class\\n"),metaDiagnostic.Replace("style2_class","not_applicable"),diagnostic.Replace("not_applicable","script_text"),metaDiagnostic.Replace("\"shadowMetadata\":\"style2_class\"","\"shadowMetadata\":\"https://private.example/\"")})
    Verify(BrowserCosmeticPanels.ParseDiagnostic(invalid) is null,"metadata raw values, malformed labels and inconsistent reason rejected");
Verify(BrowserCosmeticPanels.Parse(metaDiagnostic) is null,"metadata diagnosis cannot be hide or memory rule");

var root=Path.Combine(Path.GetTempPath(),"adskill-cosmetic-"+Guid.NewGuid().ToString("N"));
try {
    var file=Path.Combine(root,"memory.txt");
    const string page="https://manhuaplus.com/manga/synthetic/chapter-954/",next="https://manhuaplus.com/manga/synthetic/chapter-955/",other="https://manhuaplus.com/manga/other/chapter-955/";
    var scope=BrowserCosmeticPanels.ManualScope(page);
    Verify(scope is not null&&scope==BrowserCosmeticPanels.ManualScope(next)&&scope!=BrowserCosmeticPanels.ManualScope(other)&&!scope.Contains("synthetic"),"manual scope hashes only canonical chapter series");
    Verify(BrowserCosmeticPanels.ManualScope(page+"?token=private") is null&&BrowserCosmeticPanels.ManualScope(origin+"/login") is null&&BrowserCosmeticPanels.ManualScope("https://manhuaplus.com:444/manga/synthetic/chapter-954/") is null,"manual scope excludes query/login/nonstandard origin");
    var manualFile=Path.Combine(root,"manual.txt");var picked=new BrowserCosmeticPanels.ManualStore(manualFile);
    Verify(!picked.Set(page,rule)&&picked.Get(page) is null,"manual store refuses direct legacy type");
    Verify(picked.Set(page,manual)&&new BrowserCosmeticPanels.ManualStore(manualFile).Get(next)==manual&&picked.Get(other) is null,"manual rule same series only");
    Verify(File.ReadAllText(manualFile).Trim()==scope+"|adskeeper-manual|DIV|868490"&&!File.ReadAllText(manualFile).Contains("chapter-"),"manual store has only digest and typed widget identity");
    Verify(picked.Set(next,null)&&picked.Get(page) is null,"forget manual within exact series");
    Verify(picked.Set(page,shadow)&&picked.Get(next)==shadow&&picked.Get(other) is null,"separate shadow rule same series only");
    Verify(picked.Set(next,null)&&picked.Get(page) is null,"forget shadow within exact series");
    Verify(picked.Set(page,creative)&&picked.Get(next)==creative&&picked.Get(other) is null,"separate creative rule same series only");
    Verify(picked.Set(next,null)&&picked.Get(page) is null,"forget creative within exact series");
    var store=new BrowserCosmeticPanels.Store(file);
    Verify(store.Get(origin) is null,"memory absent by default");
    Verify(!store.Set("https://example.net",rule)&&!store.Set(origin,manual)&&!store.Set(origin,shadow)&&!store.Set(origin,creative),"foreign origin and manual-to-legacy migration denied");
    Verify(store.Set(origin,rule),"explicit remember");
    Verify(File.ReadAllLines(file).SequenceEqual(new[]{origin+"|adskeeper|DIV|868490"}),"only exact origin and numeric public widget identity stored");
    Verify(new BrowserCosmeticPanels.Store(file).Get(origin)==rule,"fresh store recalls persisted rule");
    Verify(store.Get("https://www.manhuaplus.com") is null,"distinct origin does not inherit");
    Verify(store.Set(origin,wrapper)&&new BrowserCosmeticPanels.Store(file).Get(origin)==wrapper,"wrapper identity persists separately");
    Verify(store.Set("https://www.manhuaplus.com",rule with{Slot="7"}),"second exact site origin");
    Verify(store.Set(origin,null)&&store.Get(origin) is null,"forget removes exact origin");
    Verify(store.Get("https://www.manhuaplus.com")?.Slot=="7","forget does not erase another origin");
    File.WriteAllText(file,"unexpected");
    Verify(store.Get(origin) is null,"malformed storage fail closed");
}finally{if(Directory.Exists(root))Directory.Delete(root,true);}
