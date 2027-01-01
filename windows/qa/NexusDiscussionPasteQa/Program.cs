using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace AdsKill.Windows;

internal static class NativeDiscussionPasteQa
{
    [DllImport("user32.dll", EntryPoint="SendMessageW")]
    private static extern nint SendMessage(nint hwnd,uint msg,nint wParam,nint lParam);
    private const uint WmPaste=0x0302;
    private static void Need(bool condition,string message) {
        if(!condition)throw new InvalidOperationException(message);
    }
    private static IEnumerable<Control> Children(Control c) {
        foreach(Control child in c.Controls) {
            yield return child;
            foreach(var descendant in Children(child))yield return descendant;
        }
    }
    private static void Paste(TextBox field,string text) {
        field.Clear();
        var handle=field.Handle;
        Clipboard.SetText(text,TextDataFormat.UnicodeText);
        Need(Clipboard.GetText(TextDataFormat.UnicodeText)==text,"Synthetic clipboard readback differs");
        SendMessage(handle,WmPaste,0,0);
    }
    [STAThread]
    private static int Main() {
        var request=new NexusDiscussionRequest([new(1,"A"),new(2,"B")],null,()=>true,_=>true);
        using var form=NexusDiscussionDialog.Create(request,()=>true)
            ?? throw new InvalidOperationException("Actual discussion dialog unavailable");
        var question=Children(form).OfType<TextBox>().Single(x=>x.AccessibleName=="Domanda unica del gruppo");
        var reply=Children(form).OfType<TextBox>().Single(x=>x.AccessibleName=="Incolla risposta attribuita (max 1536 byte UTF-8)");
        try {
            int q=NexusDiscussionCase.MaxQuestionBytes,r=NexusDiscussionCase.MaxReplyBytes;
            // Paste to the real dialog controls using native WM_PASTE, not Text assignment.
            string longQuestion=new string('q',q)+" MUST NOT DISAPPEAR";
            Paste(question,longQuestion);
            Need(question.Text.Length==q+1,"Question overflow sentinel lost by WinForms");
            Need(NexusDiscussionCase.Create(question.Text,[1,2],1,true,()=>true) is null,
                "Over-limit pasted question must not start a case");
            string qExact=new string('q',q-2)+"é";
            Paste(question,qExact);
            Need(question.Text==qExact&&Encoding.UTF8.GetByteCount(question.Text)==q,"Exact UTF-8 question altered");
            var discussion=NexusDiscussionCase.Create(question.Text,[1,2],1,true,()=>true)
                ?? throw new InvalidOperationException("Exact Unicode question refused");
            var packet=discussion.Prepare(true)??throw new InvalidOperationException("No valid first turn");
            Need(discussion.RecordClipboard(packet,packet.Text,true)&&discussion.DeclareTransfer(packet,true),
                "Synthetic local handoff could not be established");
            string longReply=new string('r',r)+" otherwise REJECT";
            Paste(reply,longReply);
            Need(reply.Text.Length==r+1,"Reply overflow sentinel lost by WinForms");
            Need(!discussion.ImportReply(packet,reply.Text,true)&&discussion.History.Count==0&&discussion.Status().AwaitingReply,
                "Truncated oversized reply must not advance");
            string unicodeOver=new string('r',r-1)+"é";
            Paste(reply,unicodeOver);
            Need(reply.Text==unicodeOver&&Encoding.UTF8.GetByteCount(reply.Text)==r+1,
                "Unicode overflow fixture altered");
            Need(!discussion.ImportReply(packet,reply.Text,true)&&discussion.History.Count==0&&discussion.Status().AwaitingReply,
                "Unicode byte overflow must not advance");
            string exact=new string('r',r-2)+"é";
            Paste(reply,exact);
            Need(reply.Text==exact&&Encoding.UTF8.GetByteCount(reply.Text)==r,
                "Exact Unicode reply altered");
            Need(discussion.ImportReply(packet,reply.Text,true)&&discussion.History.Count==1&&
                discussion.History[0].OwnerAttributedText==exact,"Exact Unicode reply must advance once unchanged");
            // Another independent turn: exact ASCII boundary also remains valid.
            packet=discussion.Prepare(true)??throw new InvalidOperationException("No second turn");
            Need(discussion.RecordClipboard(packet,packet.Text,true)&&discussion.DeclareTransfer(packet,true),"Second local receipt failed");
            string ascii=new string('a',r);
            Paste(reply,ascii);
            Need(reply.Text==ascii&&discussion.ImportReply(packet,reply.Text,true)&&discussion.History.Count==2,
                "Exact ASCII reply must advance unchanged");
            Paste(question,new string('q',q));
            Need(NexusDiscussionCase.Create(question.Text,[1,2],1,true,()=>true) is not null,
                "Exact ASCII question must remain valid");
            Console.WriteLine("NEXUS_NATIVE_PASTE_OK: ASCII and UTF-8 valid bounds; oversized question/reply rejected; no turn advance");
            return 0;
        } finally { Clipboard.Clear(); }
    }
}
