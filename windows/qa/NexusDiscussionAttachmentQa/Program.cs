using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AdsKill.Windows;

// Test-only local picker and shell adapters. Real WinForms controls, native
// MessageBox prompts, case/receipt implementation and clipboard are unchanged.
// No WebView/provider, login, network, actual Explorer or upload.
internal static class FixturePicker {
    internal static string ZipPath="",Parent="";
    internal static int ZipChoices,FolderChoices;
}
internal sealed class OpenFileDialog:IDisposable {
    public bool CheckFileExists{get;set;} public bool Multiselect{get;set;}
    public bool ValidateNames{get;set;} public string Filter{get;set;}="";
    public string FileName=>FixturePicker.ZipPath;
    public DialogResult ShowDialog(IWin32Window owner) {
        if(!Filter.Contains("*.zip",StringComparison.Ordinal)||!File.Exists(FileName))return DialogResult.Cancel;
        FixturePicker.ZipChoices++;return DialogResult.OK;
    }
    public void Dispose(){}
}
internal sealed class FolderBrowserDialog:IDisposable {
    public string Description{get;set;}="";public bool ShowNewFolderButton{get;set;}
    public string SelectedPath=>FixturePicker.Parent;
    public DialogResult ShowDialog(IWin32Window owner) {
        if(!Directory.Exists(SelectedPath))return DialogResult.Cancel;
        FixturePicker.FolderChoices++;return DialogResult.OK;
    }
    public void Dispose(){}
}
internal static class NexusLocalContextShell {
    internal static readonly List<string> Paths=[];
    internal static string RequestOpen(NexusLocalContextArchive.AuditExportReceipt receipt,Func<ProcessStartInfo,Process?> ignored) {
        NexusLocalContextArchive.VerifyAuditExportReceipt(receipt);
        Paths.Add(receipt.DirectoryPath);
        return "Richiesta apertura simulata: nessun Explorer, nessun invio.";
    }
}

internal static class NativeDiscussionAttachmentQa {
    private static void Need(bool condition,string code) {if(!condition)throw new InvalidOperationException(code);}
    private static string Stage="startup";
    // The alternate-credential process has no reliable attached stdout.
    // Append only finite QA receipts to the parent's precreated synthetic log.
    private static string? ReceiptPath;
    private static void Receipt(string value) {
        if(ReceiptPath is null)return;
        Need(value.Length<=200 && value.StartsWith("NEXUS_ATTACHMENT_UI_",StringComparison.Ordinal)
            && !value.Contains('\r') && !value.Contains('\n'),"receipt-format");
        File.AppendAllText(ReceiptPath,value+Environment.NewLine,Encoding.ASCII);
    }
    private enum PromptKind { ExportConfirm, ExportAcknowledgement, AttachmentChoice, StartDiscussion, OpenReceipt, DeclareReceipt, CopyTurn, TransferTurn, ImportReply, SaveTranscript, RecopyTurn }
    private sealed class ExpectedPrompt(PromptKind kind,string stage,string text,int id) {
        internal PromptKind Kind {get;}=kind;
        internal string Stage {get;}=stage;
        internal string Text {get;}=text;
        internal int Id {get;}=id;
        internal bool Attempted,Posted;
        internal nint Window;
    }
    private static readonly Queue<ExpectedPrompt> Confirmations=new();
    private static bool HandlingPrompt;
    private static int CaseNumber;
    private static readonly HashSet<string> Diagnostics=new(StringComparer.Ordinal);
    private static void Trace(string category) {
        // Only fixed stage/enum/category tokens; no window handles, display text, paths or source.
        string line=$"NEXUS_ATTACHMENT_UI_DIAG case-{CaseNumber} {Stage} {category}";
        if(Diagnostics.Count<120&&Diagnostics.Add(line))Receipt(line);
    }
    private const uint WmPaste=0x0302,BmClick=0x00F5,WmClose=0x0010;
    private delegate bool EnumProc(nint hwnd,nint param);
    [DllImport("kernel32.dll")]private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]private static extern bool EnumThreadWindows(uint id,EnumProc proc,nint param);
    [DllImport("user32.dll")]private static extern bool EnumChildWindows(nint hwnd,EnumProc proc,nint param);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetWindowText(nint hwnd,StringBuilder text,int max);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetClassName(nint hwnd,StringBuilder text,int max);
    [DllImport("user32.dll")]private static extern nint GetDlgItem(nint hwnd,int id);
    [DllImport("user32.dll")]private static extern int GetDlgCtrlID(nint hwnd);
    [DllImport("user32.dll")]private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]private static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")]private static extern nint SetActiveWindow(nint hwnd);
    [DllImport("user32.dll")]private static extern nint GetActiveWindow();
    [DllImport("user32.dll")]private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll",EntryPoint="SendMessageW")]private static extern nint SendMessage(nint hwnd,uint msg,nint wp,nint lp);
    [DllImport("user32.dll",EntryPoint="PostMessageW")]private static extern bool PostMessage(nint hwnd,uint msg,nint wp,nint lp);
    private static string Read(nint hwnd,bool cls=false) {
        var b=new StringBuilder(16000);
        if(cls)GetClassName(hwnd,b,b.Capacity);else GetWindowText(hwnd,b,b.Capacity);
        return b.ToString();
    }
    private static nint OwnedPrompt() {
        nint result=0;
        EnumThreadWindows(GetCurrentThreadId(),(hwnd,_)=>{
            if(Read(hwnd,true)=="#32770"&&Read(hwnd)=="AIVEXUS Nexus"){result=hwnd;return false;}
            return true;
        },0);
        return result;
    }
    private static void Expect(PromptKind kind) {
        var (fragment,id)=kind switch {
            PromptKind.ExportConfirm=>("Creare i TXT completi",6),
            PromptKind.ExportAcknowledgement=>("Cartella preparata e verificata",1),
            PromptKind.AttachmentChoice=>("Confermare tutti i TXT",6),
            PromptKind.StartDiscussion=>("Avviare una sola discussione",6),
            PromptKind.OpenReceipt=>("Aprire cartella TXT verificata",6),
            PromptKind.DeclareReceipt=>("Dichiari che indice e tutte",6),
            PromptKind.CopyTurn=>("Copiare esattamente il turno",6),
            PromptKind.TransferTurn=>("Dichiari di aver trasferito",6),
            PromptKind.ImportReply=>("Attribuire questa risposta",6),
            PromptKind.SaveTranscript=>("Salvare domanda, evidenza comune",6),
            PromptKind.RecopyTurn=>("Ricopiare lo stesso turno",6),
            _=>throw new InvalidOperationException("prompt-kind")
        };
        Confirmations.Enqueue(new(kind,Stage,fragment,id));
    }
    private static bool ObserveClosedPrompt() {
        if(!Confirmations.TryPeek(out var expected)||!expected.Attempted)return true;
        // A posted click is not an acknowledgement; consume only after the actual
        // native MessageBox window is destroyed. No post/retry against another window.
        if(!expected.Posted||IsWindow(expected.Window))return false;
        Trace(expected.Kind+"-closed");
        Confirmations.Dequeue();
        return true;
    }
    private static void HandlePrompt() {
        if(HandlingPrompt){Trace("prompt-reentrant");return;}
        HandlingPrompt=true;
        try {
            if(!ObserveClosedPrompt())return;
            if(!Confirmations.TryPeek(out var expected))return;
            if(expected.Stage!=Stage){Trace(expected.Kind+"-stage-mismatch");return;}
            nint hwnd=OwnedPrompt();
            if(hwnd==0){Trace(expected.Kind+"-no-dialog");return;}
            var body=new StringBuilder();
            EnumChildWindows(hwnd,(child,_)=>{body.Append(Read(child));return true;},0);
            if(!body.ToString().Contains(expected.Text,StringComparison.Ordinal)){Trace(expected.Kind+"-text-mismatch");return;}
            Trace(expected.Kind+"-matched");
            var button=GetDlgItem(hwnd,expected.Id);
            if(button==0&&expected.Kind==PromptKind.ExportAcknowledgement) {
                // Runner evidence: genuine export finished; the exact informational
                // MessageBox matched but had no direct child IDOK. Only this known
                // confirmation may use a unique visible/enabled native OK button.
                int count=0,bodyMatches=0; nint candidate=0;
                string prefix="Cartella preparata e verificata:\n"+
                    Path.Combine(FixturePicker.Parent,"Nexus-TXT-review-"+new string('1',12)+"-");
                const string suffix="\n\nNon è stato inviato nulla.";
                EnumChildWindows(hwnd,(child,_)=>{
                    string label=Read(child),cls=Read(child,true);
                    string message=label.Replace("\r\n","\n",StringComparison.Ordinal);
                    if(message.StartsWith(prefix,StringComparison.Ordinal)&&message.EndsWith(suffix,StringComparison.Ordinal)&&
                        message.Length==prefix.Length+32+suffix.Length&&
                        Regex.IsMatch(message.Substring(prefix.Length,32),@"\A[a-f0-9]{32}\z"))bodyMatches++;
                    if(cls.Equals("Button",StringComparison.OrdinalIgnoreCase)&&
                        IsWindowVisible(child)&&IsWindowEnabled(child)&&label=="OK") {
                        count++;candidate=child;
                    }
                    return true;
                },0);
                Trace(expected.Kind+(bodyMatches==1?"-fallback-exact-body":"-fallback-body-mismatch"));
                Trace(expected.Kind+(count==0?"-fallback-zero":count==1?"-fallback-one-Button":"-fallback-many"));
                if(count==1&&bodyMatches==1) {
                    int id=GetDlgCtrlID(candidate);
                    Trace(expected.Kind+(id==1?"-fallback-idok":id==0?"-fallback-idzero":"-fallback-idother"));
                    button=candidate;
                }
            }
            if(button==0){Trace(expected.Kind+"-no-button");return;}
            Trace(expected.Kind+"-button-found");
            // Exactly one attempt for this expected native prompt.
            expected.Attempted=true;expected.Window=hwnd;
            SetActiveWindow(hwnd);
            if(GetActiveWindow()!=hwnd){Trace(expected.Kind+"-inactive");return;}
            Trace(expected.Kind+"-active");
            expected.Posted=PostMessage(button,BmClick,0,0);
            Trace(expected.Kind+(expected.Posted?"-posted":"-post-failed"));
        } finally {HandlingPrompt=false;}
    }
    private static void ObserveExportStatus() {
        if(Stage!="modal-export")return;
        var f=Application.OpenForms.Cast<Form>().SingleOrDefault(x=>x.Text=="Nexus · contesto repository offline");
        if(f is null){Trace("status-no-dialog");return;}
        var value=Label(f,"Esito verifica contesto offline").Text;
        string category=value.StartsWith("Esportazione locale in corso",StringComparison.Ordinal)?"exporting":
            value.StartsWith("Esportazione rifiutata",StringComparison.Ordinal)?"rejected":
            value.StartsWith("Esportazione locale terminata per una revisione non più attuale",StringComparison.Ordinal)||
            value.StartsWith("Anteprima, selezione o inventario non più valido",StringComparison.Ordinal)?"stale":
            value.StartsWith("Cartella locale pronta",StringComparison.Ordinal)?"exported":
            value.StartsWith("Esportazione non completata",StringComparison.Ordinal)||
            value.StartsWith("Esportazione annullata",StringComparison.Ordinal)?"error":"other";
        Trace("status-"+category);
    }
    private static IEnumerable<Control> All(Control c) {
        foreach(Control child in c.Controls){yield return child;foreach(var n in All(child))yield return n;}
    }
    private static T Find<T>(Control c,Func<T,bool> match) where T:Control=>All(c).OfType<T>().Single(match);
    private static Button Button(Form f,string name)=>Find<Button>(f,x=>x.Text==name);
    private static Label Label(Form f,string name)=>Find<Label>(f,x=>x.AccessibleName==name);
    private static void Click(Form f,string text) {
        var b=Button(f,text);Need(b.Enabled,"disabled-button");b.PerformClick();
    }
    private static async Task Wait(Func<bool> ready,string code) {
        var timer=Stopwatch.StartNew();
        while(!ready()) {if(timer.Elapsed>TimeSpan.FromSeconds(15))throw new InvalidOperationException(code);await Task.Delay(50);}
    }
    private static void Paste(TextBox field,string text) {
        field.Clear();Clipboard.SetText(text,TextDataFormat.UnicodeText);
        Need(Clipboard.GetText(TextDataFormat.UnicodeText)==text,"fixture-clipboard");
        SendMessage(field.Handle,WmPaste,0,0);Need(field.Text==text,"fixture-paste");
    }
    private static string Git(string kind,byte[] data)=>Convert.ToHexString(SHA1.HashData(Encoding.ASCII.GetBytes(kind+" "+data.Length+"\0").Concat(data).ToArray())).ToLowerInvariant();
    private static string Tree(params(string Mode,string Name,string Hash)[] entries) {
        using var m=new MemoryStream();
        foreach(var e in entries){m.Write(Encoding.UTF8.GetBytes(e.Mode+" "+e.Name+"\0"));m.Write(Convert.FromHexString(e.Hash));}
        return Git("tree",m.ToArray());
    }
    private static NexusLocalContextArchive.Identity Fixture(string root) {
        byte[] a=Encoding.UTF8.GetBytes(new string('a',600000)),b=Encoding.UTF8.GetBytes(new string('b',600000)),icon=[0xff,0];
        string ah=Git("blob",a),bh=Git("blob",b),ih=Git("blob",icon);
        var id=new NexusLocalContextArchive.Identity("fixture/review",new string('1',40),
            Tree(("100644","README.md",ah),("40000","docs",Tree(("100644","note.txt",bh))),("100644","icon.ico",ih)));
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new {
            schema=1,repository=id.Repository,commit=id.Commit,tree_sha1=id.TreeSha,
            metadata_tree_recomputed=true,raw_archive_sha256=new string('a',64),
            verified_all_tracked_blobs=3,verified_all_tracked_bytes=a.Length+b.Length+icon.Length,
            selected_for_owner_preview=2,selected_bytes=a.Length+b.Length,upload_authorized=false,external_analysis_demonstrated=false,
            excluded=new[]{new {path="icon.ico",reason="binary"}},
            files=new[]{
                new{path="README.md",mode="100644",blob_sha1=ah,bytes=a.Length,selected=true},
                new{path="docs/note.txt",mode="100644",blob_sha1=bh,bytes=b.Length,selected=true},
                new{path="icon.ico",mode="100644",blob_sha1=ih,bytes=icon.Length,selected=false}
            }});
        FixturePicker.ZipPath=Path.Combine(root,"synthetic.zip");FixturePicker.Parent=root;
        using var stream=File.Create(FixturePicker.ZipPath);
        using var zip=new ZipArchive(stream,ZipArchiveMode.Create);
        void Add(string name,byte[] data) {
            var e=zip.CreateEntry(name);e.ExternalAttributes=unchecked((int)(0x8000u<<16));
            using var output=e.Open();output.Write(data);
        }
        Add("receipt.json",receipt);Add("LEGGIMI.txt",Encoding.UTF8.GetBytes("synthetic"));
        Add("import-folder/README.md",a);Add("import-folder/docs/note.txt",b);
        return id;
    }
    private static NexusSharedAuditSession OpenModal(Form host,NexusLocalContextArchive.Identity id) {
        Stage="modal-choose";
        int stage=0;Exception? failure=null;
        using var driver=new System.Windows.Forms.Timer{Interval=80};
        driver.Tick+=(_,_)=>{
            try {
                var f=Application.OpenForms.Cast<Form>().SingleOrDefault(x=>x.Text=="Nexus · contesto repository offline");
                if(f is null||OwnedPrompt()!=0)return;
                if(stage==0) {
                    stage=1;
                    Click(f,"Scegli ZIP di revisione");
                    Find<CheckBox>(f,x=>x.Text.StartsWith("Confermo repository pubblico",StringComparison.Ordinal)).Checked=true;
                    Click(f,"Verifica archivio e apri anteprima");
                } else if(stage==1) {
                    var reviewed=Find<CheckBox>(f,x=>x.Text.StartsWith("Ho esaminato lo ZIP",StringComparison.Ordinal));
                    if(!reviewed.Enabled)return;
                    Stage="modal-export";stage=2;
                    reviewed.Checked=true;
                    Expect(PromptKind.ExportConfirm);Expect(PromptKind.ExportAcknowledgement);
                    Click(f,"Esporta TXT completi (archivio locale)");
                } else if(stage==2) {
                    var box=Find<CheckBox>(f,x=>x.Text.StartsWith("Discussione con tutti i TXT",StringComparison.Ordinal));
                    if(!box.Enabled||Confirmations.Count!=0)return;
                    Stage="modal-attach-choice";stage=3;box.Checked=true;Expect(PromptKind.AttachmentChoice);
                    Click(f,"Usa ZIP per discussione di gruppo");
                }
            } catch(Exception ex){failure=ex;driver.Stop();Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text=="Nexus · contesto repository offline")?.Close();}
        };
        driver.Start();
        var session=NexusLocalContextDialog.Open(host,()=>id,id.Repository,forDiscussion:true);
        driver.Stop();
        ObserveClosedPrompt();
        Need(failure is null&&stage==3&&Confirmations.Count==0&&session?.Attachments is not null,"modal-full-receipt");
        Need(session!.Attachments!.Receipt.Files.Count==3,"multipart");
        Receipt("NEXUS_ATTACHMENT_UI_MODAL_OK index+2 parts; native confirmations; picker fixtures only");
        return session;
    }
    private static async Task Exercise(Form host,NexusLocalContextArchive.Identity id,bool mutate) {
        CaseNumber++;
        var session=OpenModal(host,id);
        int[] live=[1,2];var group=new NexusGroup();
        Need(group.Select(live,live)&&live.All(x=>group.ReplaceIntents(x,id.Repository,[NexusGroup.Scope.AuditRead],live)),"simulated-intent");
        var bindings=live.Select(x=>new NexusSharedAuditRecipient(x,new object(),new object())).ToArray();
        NexusSharedAuditRecipient? Current(int serial)=>bindings.SingleOrDefault(x=>x.Serial==serial);
        bool Authority()=>live.All(x=>group.Participants(live).Contains(x)&&group.HasIntent(x,id.Repository,NexusGroup.Scope.AuditRead,live)&&bindings[x-1].Matches(Current(x)));
        var opened=new List<int>();
        var request=new NexusDiscussionRequest([new(1,"Reviewer A"),new(2,"Reviewer B")],session,Authority,
            serial=>{if(!Authority()||!live.Contains(serial))return false;opened.Add(serial);return true;});
        using(var discussion=NexusDiscussionDialog.Create(request,()=>!host.IsDisposed)??throw new InvalidOperationException("modeless-create")) {
        discussion.Show(host);
        var status=Label(discussion,"Stato discussione");
        var progress=Label(discussion,"Fase e turno discussione");
        var question=Find<TextBox>(discussion,x=>x.AccessibleName=="Domanda unica del gruppo");
        var reply=Find<TextBox>(discussion,x=>x.AccessibleName=="Incolla risposta attribuita (max 1536 byte UTF-8)");
        var preview=Find<TextBox>(discussion,x=>x.AccessibleName=="Anteprima esatta del turno");
        var history=Find<TextBox>(discussion,x=>x.AccessibleName=="Cronologia attribuita e sintesi (non verificata)");
        var prepare=Button(discussion,"Prepara prossimo turno");
        var open=Button(discussion,"Apri TXT e scheda del prossimo revisore");
        var declare=Button(discussion,"Dichiaro tutti gli allegati nel turno corrente");
        Stage="modeless-start";Paste(question,"Synthetic audit question");
        Find<ComboBox>(discussion,x=>x.AccessibleName=="Revisore per la sintesi").SelectedIndex=0;
        Expect(PromptKind.StartDiscussion);Click(discussion,"Avvia discussione");
        await Wait(()=>open.Enabled,"start-not-ready");
        Need(!declare.Enabled&&!prepare.Enabled&&progress.Text.Contains("0/5"),"start-declaration-gate");
        int pathsBefore=NexusLocalContextShell.Paths.Count;
        var receipt=session.Attachments!.Receipt;
        Stage="first-attachment";
        Expect(PromptKind.OpenReceipt);open.PerformClick();
        await Wait(()=>declare.Enabled,"folder-not-ready");
        Need(NexusLocalContextShell.Paths.Count==pathsBefore+1&&NexusLocalContextShell.Paths.Last()==receipt.DirectoryPath&&opened.SequenceEqual(new[]{1})&&!prepare.Enabled,"exact-first-folder-tab");
        Expect(PromptKind.DeclareReceipt);declare.PerformClick();
        await Wait(()=>prepare.Enabled,"declaration-not-ready");
        Stage="first-preview";prepare.PerformClick();
        var copy=Button(discussion,"Conferma copia e apri scheda");
        var recopy=Button(discussion,"Ricopia turno in attesa");
        await Wait(()=>copy.Enabled,"preview-not-ready");
        Need(!recopy.Enabled,"recopy-before-handoff");
        string packet=preview.Text;
        Need(receipt.Files.All(x=>packet.Contains(x.Name)&&packet.Contains(x.Sha256))&&!packet.Contains(receipt.DirectoryPath)&&
            !packet.Contains(new string('a',100))&&packet.Contains("not externally verified")&&packet.Contains("Turn 1/5"),"first-manifest");
        Stage="first-copy";Expect(PromptKind.CopyTurn);copy.PerformClick();
        var transfer=Button(discussion,"Dichiaro lotto trasferito");
        await Wait(()=>transfer.Enabled,"copy-not-ready");
        Need(Clipboard.GetText(TextDataFormat.UnicodeText)==packet&&opened.SequenceEqual(new[]{1,1}),"copy-exact-tab");
        Stage="first-recopy";Need(recopy.Enabled,"recopy-pending-enabled");
        Clipboard.SetText("synthetic manually replaced clipboard",TextDataFormat.UnicodeText);
        var preRecopyProgress=progress.Text;
        Expect(PromptKind.RecopyTurn);recopy.PerformClick();
        await Wait(()=>recopy.Enabled&&status.Text.StartsWith("Stesso turno ricopiato e verificato",StringComparison.Ordinal),"recopy-receipt");
        Need(Clipboard.GetText(TextDataFormat.UnicodeText)==packet&&progress.Text==preRecopyProgress&&
            transfer.Enabled&&opened.SequenceEqual(new[]{1,1})&&NexusLocalContextShell.Paths.Count==pathsBefore+1,
            "recopy-exact-no-new-turn-or-open");
        Stage="first-transfer";Expect(PromptKind.TransferTurn);transfer.PerformClick();
        var import=Button(discussion,"Importa risposta attribuita");
        await Wait(()=>import.Enabled,"transfer-not-ready");
        Clipboard.SetText("synthetic after declaration",TextDataFormat.UnicodeText);
        Need(!recopy.Enabled,"recopy-after-transfer");recopy.PerformClick();
        Need(Clipboard.GetText(TextDataFormat.UnicodeText)=="synthetic after declaration","recopy-declared-clipboard-unchanged");
        Receipt("NEXUS_ATTACHMENT_UI_RECOPY_EXACT_PENDING");
        Stage="first-import";Paste(reply,"Synthetic reply, evidence not verified.");
        Expect(PromptKind.ImportReply);import.PerformClick();
        await Wait(()=>open.Enabled&&progress.Text.Contains("1/5"),"import-not-ready");
        Need(history.Text.Contains("Synthetic reply")&&!prepare.Enabled&&!declare.Enabled,"next-recipient-fresh-required");
        Stage="second-attachment";Expect(PromptKind.OpenReceipt);open.PerformClick();
        await Wait(()=>declare.Enabled,"second-folder-not-ready");
        Need(opened.SequenceEqual(new[]{1,1,2})&&NexusLocalContextShell.Paths.Count==pathsBefore+2&&!prepare.Enabled,"exact-second-folder-tab");
        Expect(PromptKind.DeclareReceipt);declare.PerformClick();
        await Wait(()=>prepare.Enabled,"second-declaration-not-ready");
        prepare.PerformClick();await Wait(()=>copy.Enabled,"second-preview-not-ready");
        Need(preview.Text.Contains("Turn 2/5")&&preview.Text.Contains(session.Attachments.Manifest)&&!preview.Text.Contains("Synthetic reply"),"second-independent-manifest");
        Receipt("NEXUS_ATTACHMENT_UI_TURNS_OK exact first turn and fresh second recipient; simulated tabs");
        Stage=mutate?"receipt-change":"membership-loss";
        int opens=opened.Count,folders=NexusLocalContextShell.Paths.Count;
        string originalClipboard=Clipboard.GetText(TextDataFormat.UnicodeText);
        if(mutate) {
            string part=Path.Combine(receipt.DirectoryPath,receipt.Files[2].Name);
            byte[] data=File.ReadAllBytes(part);data[^1]^=1;File.WriteAllBytes(part,data);
            Expect(PromptKind.CopyTurn);copy.PerformClick();
        } else group.RevokeIntents(2,id.Repository,live);
        await Wait(()=>status.Text.Contains("revocata",StringComparison.OrdinalIgnoreCase),"revocation-not-observed");
        Need(history.Text==""&&preview.Text==""&&!copy.Enabled&&!recopy.Enabled&&!open.Enabled&&!prepare.Enabled&&
            opened.Count==opens&&NexusLocalContextShell.Paths.Count==folders&&
            Clipboard.GetText(TextDataFormat.UnicodeText)==originalClipboard,"revocation-no-advance");
        Receipt(mutate?"NEXUS_ATTACHMENT_UI_TAMPER_REVOKED":"NEXUS_ATTACHMENT_UI_MEMBERSHIP_REVOKED");
        Receipt($"NEXUS_ATTACHMENT_UI_CLOSE case-{CaseNumber} before-close");
        discussion.Close();
        Need(discussion.IsDisposed,"close-not-disposed");
        Receipt($"NEXUS_ATTACHMENT_UI_CLOSE case-{CaseNumber} after-close");
        } // Deliberately dispose again, as the original using declaration did.
        Receipt($"NEXUS_ATTACHMENT_UI_CLOSE case-{CaseNumber} after-dispose");
    }
    private static async Task ExerciseTranscript(Form host,string root) {
        CaseNumber++;Stage="transcript-start";
        bool current=true;
        var request=new NexusDiscussionRequest([new(5,"Reviewer A"),new(9,"Reviewer B")],null,()=>current,_=>current);
        using var discussion=NexusDiscussionDialog.Create(request,()=>!host.IsDisposed)??throw new InvalidOperationException("transcript-create");
        discussion.Show(host);
        var status=Label(discussion,"Stato discussione");
        var progress=Label(discussion,"Fase e turno discussione");
        var save=Button(discussion,"Salva discussione conclusa in locale");
        var question=Find<TextBox>(discussion,x=>x.AccessibleName=="Domanda unica del gruppo");
        var reply=Find<TextBox>(discussion,x=>x.AccessibleName=="Incolla risposta attribuita (max 1536 byte UTF-8)");
        var preview=Find<TextBox>(discussion,x=>x.AccessibleName=="Anteprima esatta del turno");
        Need(!save.Enabled&&!Directory.EnumerateDirectories(root,"Nexus-discussione-*").Any(),"transcript-before-start");
        Paste(question,"Synthetic completed audit question");
        Find<ComboBox>(discussion,x=>x.AccessibleName=="Revisore per la sintesi").SelectedIndex=0;
        Expect(PromptKind.StartDiscussion);Click(discussion,"Avvia discussione");
        var prepare=Button(discussion,"Prepara prossimo turno");
        var copy=Button(discussion,"Conferma copia e apri scheda");
        var transfer=Button(discussion,"Dichiaro lotto trasferito");
        var import=Button(discussion,"Importa risposta attribuita");
        var hashes=new List<string>();
        for(int i=1;i<=5;i++) {
            Stage="transcript-turn-"+i;
            await Wait(()=>prepare.Enabled,"transcript-prepare");
            Need(!save.Enabled,"transcript-premature-save");
            prepare.PerformClick();await Wait(()=>copy.Enabled,"transcript-preview");
            hashes.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(preview.Text))).ToLowerInvariant());
            Expect(PromptKind.CopyTurn);copy.PerformClick();await Wait(()=>transfer.Enabled,"transcript-copy");
            Expect(PromptKind.TransferTurn);transfer.PerformClick();await Wait(()=>import.Enabled,"transcript-transfer");
            Paste(reply,"Synthetic attributed reply "+i);
            Expect(PromptKind.ImportReply);import.PerformClick();
            await Wait(()=>progress.Text.Contains(i+"/5"),"transcript-import");
        }
        Stage="transcript-save";await Wait(()=>save.Enabled,"transcript-complete");
        Need(!Directory.EnumerateDirectories(root,"Nexus-discussione-*").Any(),"transcript-not-automatic");
        string clipboard=Clipboard.GetText(TextDataFormat.UnicodeText);
        Expect(PromptKind.SaveTranscript);save.PerformClick();
        await Wait(()=>status.Text.StartsWith("Discussione locale salvata e riletta:",StringComparison.Ordinal),"transcript-save-receipt");
        var file=Directory.GetFiles(Directory.EnumerateDirectories(root,"Nexus-discussione-*").Single()).Single();
        using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
        var json=doc.RootElement;
        var rows=json.GetProperty("replies").EnumerateArray().ToArray();
        Need(json.GetProperty("question").GetString()=="Synthetic completed audit question"&&rows.Length==5&&
            rows.Select(r=>r.GetProperty("owner_attributed_text").GetString()).SequenceEqual(Enumerable.Range(1,5).Select(i=>"Synthetic attributed reply "+i))&&
            rows.Select(r=>r.GetProperty("packet_sha256").GetString()).SequenceEqual(hashes)&&
            !json.GetProperty("external_read_verified").GetBoolean()&&json.GetProperty("common_evidence").ValueKind==JsonValueKind.Null&&
            Clipboard.GetText(TextDataFormat.UnicodeText)==clipboard,"transcript-exact-local-record");
        current=false;
        await Wait(()=>!save.Enabled&&status.Text.Contains("revocata"),"transcript-revoked");
        Need(Directory.EnumerateDirectories(root,"Nexus-discussione-*").Count()==1,"transcript-no-extra-output");
        discussion.Close();Need(discussion.IsDisposed,"transcript-close");
        Receipt("NEXUS_ATTACHMENT_UI_TRANSCRIPT_EXACT_LOCAL");
    }
    [STAThread]
    private static int Main() {
        try{return Run();}
        catch(Exception ex){Receipt("NEXUS_ATTACHMENT_UI_FAILURE "+Stage+" "+ex.GetType().Name);return 3;}
    }
    private static int Run() {
        Stage="identity";
        using var identity=WindowsIdentity.GetCurrent();
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted"||
            Environment.GetEnvironmentVariable("ADS_DISCUSSION_ATTACHMENT_QA")!="synthetic-local"||
            !Regex.IsMatch(identity.Name.Split('\\')[^1],@"\AAKTxtQA[a-f0-9]{8}\z")||
            new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 2;
        Stage="receipt-path";
        string account=identity.Name.Split('\\')[^1];
        string receiptRoot=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),"AdsKillAttachmentQA"+account["AKTxtQA".Length..]));
        string receiptPath=Path.Combine(receiptRoot,"qa.log");
        Need(Regex.IsMatch(receiptRoot,@"\AC:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}\z") &&
            Path.GetFullPath(Environment.CurrentDirectory).Equals(receiptRoot,StringComparison.OrdinalIgnoreCase) &&
            Directory.Exists(receiptRoot) && (File.GetAttributes(receiptRoot)&FileAttributes.ReparsePoint)==0 &&
            File.Exists(receiptPath) && (File.GetAttributes(receiptPath)&FileAttributes.ReparsePoint)==0 &&
            new FileInfo(receiptPath).Length==0,"receipt-path");
        ReceiptPath=receiptPath;
        Stage="winforms-init";ApplicationConfiguration.Initialize();
        Stage="fixture-create";
        string root=Path.Combine(Path.GetTempPath(),"AdsKillAttachmentQa-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var id=Fixture(root);int result=1;
        using var host=new Form{Text="Synthetic local discussion attachment QA",Width=500,Height=240};
        using var native=new System.Windows.Forms.Timer{Interval=60};
        var watchdog=Stopwatch.StartNew();
        native.Tick+=(_,_)=>{
            ObserveExportStatus();
            HandlePrompt();
            if(watchdog.Elapsed>TimeSpan.FromSeconds(80)) {
                Receipt("NEXUS_ATTACHMENT_UI_FAILURE watchdog-"+Stage);
                var hwnd=OwnedPrompt();if(hwnd!=0)PostMessage(hwnd,WmClose,0,0);else host.Close();
            }
        };
        host.Shown+=async (_,_)=>{
            native.Start();
            try {
                await Exercise(host,id,true);await Exercise(host,id,false);await ExerciseTranscript(host,root);
                ObserveClosedPrompt();
                Need(FixturePicker.ZipChoices==2&&FixturePicker.FolderChoices==3&&Confirmations.Count==0,"fixture-picker-or-confirmation");
                Receipt("NEXUS_ATTACHMENT_UI_PASS real dialogs/receipts/clipboard; local picker and shell fixtures; no provider");
                result=0;
            } catch(Exception ex){Receipt("NEXUS_ATTACHMENT_UI_FAILURE "+Stage+" "+(Regex.IsMatch(ex.Message,@"\A[a-z0-9-]+\z")?ex.Message:ex.GetType().Name));}
            finally {native.Stop();host.Close();}
        };
        try {Application.Run(host);}
        finally {
            Stage="fixture-cleanup";Clipboard.Clear();
            string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string resolved=Path.GetFullPath(root);
            Need(resolved.StartsWith(temp+"AdsKillAttachmentQa-",StringComparison.OrdinalIgnoreCase),"fixture-cleanup-path");
            Directory.Delete(resolved,true);
        }
        return result;
    }
}
