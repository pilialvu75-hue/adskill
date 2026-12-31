using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AdsKill.Windows;

internal static class NexusLocalContextArchiveTests
{
    private static string Git(string kind,byte[] data) =>
        Convert.ToHexString(SHA1.HashData(Encoding.ASCII.GetBytes(kind+" "+data.Length+"\0").Concat(data).ToArray())).ToLowerInvariant();
    private static string Tree(params (string Mode,string Name,string Hash)[] entries) {
        using var mem=new MemoryStream();
        foreach(var entry in entries) {
            mem.Write(Encoding.UTF8.GetBytes(entry.Mode+" "+entry.Name+"\0"));
            mem.Write(Convert.FromHexString(entry.Hash));
        }
        return Git("tree",mem.ToArray());
    }
    private sealed record Fixture(NexusLocalContextArchive.Identity Id,byte[] Manifest,byte[] Archive);
    private static byte[] Zip(Dictionary<string,byte[]> rows,string? duplicate=null,string? link=null) {
        using var memory=new MemoryStream();
        using(var z=new ZipArchive(memory,ZipArchiveMode.Create,true)) {
            void Add(string p,byte[] data) {
                var e=z.CreateEntry(p);
                e.ExternalAttributes=unchecked((int)((p==link?0xa000u:0x8000u)<<16));
                using var output=e.Open();output.Write(data);
            }
            foreach(var row in rows)Add(row.Key,row.Value);
            if(duplicate is not null)Add(duplicate,rows[duplicate]);
        }
        return memory.ToArray();
    }
    private static Fixture Make(string change="",string content="hello\n",string noteContent="nested\n") {
        byte[] readme=Encoding.UTF8.GetBytes(content),note=Encoding.UTF8.GetBytes(noteContent),icon=[0xff,0];
        var rh=Git("blob",readme);var nh=Git("blob",note);var ih=Git("blob",icon);
        var docs=Tree(("100644","note.txt",nh));
        var root=Tree(("100644","README.md",rh),("40000","docs",docs),("100644","icon.ico",ih));
        var id=new NexusLocalContextArchive.Identity("owner/repo",new string('1',40),root);
        var rows=new object[]{
            new{path="README.md",mode="100644",type="blob",sha=rh,size=readme.Length},
            new{path="docs",mode="040000",type="tree",sha=docs},
            new{path="docs/note.txt",mode="100644",type="blob",sha=nh,size=note.Length},
            new{path="icon.ico",mode="100644",type="blob",sha=ih,size=icon.Length}};
        var manifest=JsonSerializer.SerializeToUtf8Bytes(new{sha=root,truncated=change=="truncated",tree=rows});
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new {
            schema=1,repository=id.Repository,commit=id.Commit,tree_sha1=id.TreeSha,
            metadata_tree_recomputed=true,raw_archive_sha256=new string('a',64),
            verified_all_tracked_blobs=3,verified_all_tracked_bytes=readme.Length+note.Length+icon.Length,
            selected_for_owner_preview=2,selected_bytes=readme.Length+note.Length,
            upload_authorized=change=="upload",external_analysis_demonstrated=false,
            excluded=new[]{new {path="icon.ico",reason="binary"}},
            files=new[]{
                new{path="README.md",mode="100644",blob_sha1=rh,bytes=readme.Length,selected=true},
                new{path="docs/note.txt",mode="100644",blob_sha1=nh,bytes=note.Length,selected=true},
                new{path="icon.ico",mode="100644",blob_sha1=ih,bytes=icon.Length,selected=false}
            }});
        var package=new Dictionary<string,byte[]> {
            ["receipt.json"]=receipt,["LEGGIMI.txt"]=Encoding.UTF8.GetBytes("manual"),
            ["import-folder/README.md"]=change=="tampered"?Encoding.UTF8.GetBytes(new string('x',readme.Length)):readme,
            ["import-folder/docs/note.txt"]=note};
        if(change=="missing")package.Remove("import-folder/docs/note.txt");
        if(change=="extra")package["import-folder/extra.md"]=[1];
        if(change=="traversal")package["import-folder/../extra.md"]=[1];
        if(change=="case")package["IMPORT-FOLDER/readme.md"]=readme;
        return new(id,manifest,Zip(package,change=="duplicate"?"import-folder/README.md":null,
            change=="link"?"import-folder/README.md":null));
    }
    private static NexusLocalContextArchive Read(Fixture f,bool native,bool confirm=true) {
        using var zip=new MemoryStream(f.Archive);
        using var manifest=native?null:new MemoryStream(f.Manifest);
        return NexusLocalContextArchive.Inspect(zip,manifest,f.Id,confirm,native);
    }
    internal static void Run(Action<bool,string> verify) {
        var fixture=Make();
        var offline=Read(fixture,false);
        var anchored=Read(fixture,true);
        verify(offline.SelectedCount==2&&offline.Entries.Count==3&&
            offline.ReadPreview("README.md")=="hello\n"&&!offline.NativeTreeAnchor&&
            anchored.NativeTreeAnchor&&anchored.SelectedCount==2&&anchored.ReviewZipSha256==offline.ReviewZipSha256,
            "Nexus local archive: independent manifest and trusted native tree both verify selected bytes");
        void Reject(Action action,string label) {
            bool refused=false;
            try {action();}
            catch(NexusLocalContextArchive.Rejected){refused=true;}
            catch(InvalidDataException){refused=true;}
            verify(refused,label);
        }
        foreach(var change in new[]{"truncated","upload","tampered","missing","extra","traversal","case","duplicate","link"})
            Reject(()=>Read(Make(change),false),"Nexus local archive rejects "+change);
        Reject(()=>Read(Make(content:"-----BEGIN PRIVATE KEY-----"),false),"Nexus rejects obvious secret in selected bytes");
        Reject(()=>Read(fixture,false,false),"Nexus rejects missing owner confirmation");
        Reject(()=>Read(fixture with{Id=fixture.Id with{TreeSha=new string('0',40)}},true),"Nexus rejects forged trusted tree");
        Reject(()=>Read(fixture with{Id=fixture.Id with{Commit=new string('2',40)}},false),"Nexus rejects wrong commit");
        Reject(()=>offline.ReadPreview("icon.ico"),"Nexus does not expose excluded file content");
        string root=Path.Combine(Path.GetTempPath(),"nexus-context-qa-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            Reject(()=>offline.Export(root,false),"Nexus requires explicit export consent");
            string first=offline.Export(root,true);string second=offline.Export(root,true);
            verify(first!=second&&File.ReadAllText(Path.Combine(first,"import-folder","README.md"))=="hello\n"&&
                File.ReadAllText(Path.Combine(first,"import-folder","docs","note.txt"))=="nested\n"&&
                !File.Exists(Path.Combine(first,"import-folder","icon.ico"))&&
                !File.Exists(Path.Combine(first,"import-folder","receipt.json")),
                "Nexus exports only selected files to distinct fresh folders, receipt outside import");
            using var receipt=JsonDocument.Parse(File.ReadAllText(Path.Combine(first,"receipt.json")));
            verify(receipt.RootElement.GetProperty("selected_blobs_verified").GetInt32()==2&&
                !receipt.RootElement.GetProperty("excluded_contents_reverified").GetBoolean()&&
                !receipt.RootElement.GetProperty("upload_authorized").GetBoolean()&&
                !receipt.RootElement.GetProperty("external_analysis_demonstrated").GetBoolean(),
                "Nexus export receipt never implies excluded content verification, upload or audit");

            var pack=offline.BuildAuditPack();
            verify(pack.Count==2&&pack[0].Name=="context-index.txt"&&pack[1].Name=="context-part-01.txt",
                "Nexus TXT packs all selected files in one bounded packet plus index");
            using var index=JsonDocument.Parse(pack[0].Bytes);
            var ip=index.RootElement;var row=ip.GetProperty("packets")[0];
            verify(ip.GetProperty("selected_blobs_verified").GetInt32()==2&&
                ip.GetProperty("selected_bytes").GetInt64()==13&&
                ip.GetProperty("tracked_metadata_rows").GetInt32()==3&&
                ip.GetProperty("full_selected_scope_in_packets").GetBoolean()&&
                ip.GetProperty("token_count_not_measured").GetBoolean()&&
                !ip.GetProperty("upload_authorized").GetBoolean()&&
                !ip.GetProperty("external_analysis_demonstrated").GetBoolean()&&
                row.GetProperty("sha256").GetString()==Convert.ToHexString(SHA256.HashData(pack[1].Bytes)).ToLowerInvariant(),
                "Nexus TXT full partition and exact part hash; no token, provider or upload claim");
            string text=Encoding.UTF8.GetString(pack[1].Bytes);
            verify(text.Contains("\nhello\n\nNEXUS-BOUNDARY-",StringComparison.Ordinal)&&
                text.Contains("\nnested\n\nNEXUS-BOUNDARY-",StringComparison.Ordinal)&&
                !text.Contains("icon.ico",StringComparison.Ordinal)&&
                ip.GetProperty("files").EnumerateArray().Single(x=>x.GetProperty("path").GetString()=="icon.ico")
                    .GetProperty("packet").ValueKind==JsonValueKind.Null,
                "Nexus TXT exact payloads, excluded metadata only in index");
            // Focused review is an explicit subset of already verified ZIP bytes.
            var focus=offline.BuildFocusedAuditPack(["docs/note.txt"]);
            using var focusIndex=JsonDocument.Parse(focus[0].Bytes);
            var fi=focusIndex.RootElement;
            string focusPart=Encoding.UTF8.GetString(focus[1].Bytes);
            string focusMeta=Encoding.UTF8.GetString(focus[0].Bytes);
            verify(focus.Count==2&&focus.Sum(x=>x.Bytes.Length)<=NexusLocalContextArchive.FocusedAuditMaxBytes&&
                fi.GetProperty("scope").GetString()=="focused_owner_selection"&&
                fi.GetProperty("selected_blobs_verified").GetInt32()==1&&fi.GetProperty("original_verified_files").GetInt32()==2&&
                fi.GetProperty("verified_files_outside_packet").GetInt32()==1&&fi.GetProperty("tracked_rows_outside_index").GetInt32()==2&&
                !fi.GetProperty("full_selected_scope_in_packets").GetBoolean()&&
                fi.GetProperty("full_chosen_scope_in_packets").GetBoolean()&&fi.GetProperty("not_complete_repository").GetBoolean()&&
                fi.GetProperty("token_count_not_measured").GetBoolean()&&!fi.GetProperty("external_analysis_demonstrated").GetBoolean()&&
                !fi.GetProperty("upload_authorized").GetBoolean()&&
                fi.GetProperty("files").EnumerateArray().Single().GetProperty("path").GetString()=="docs/note.txt"&&
                focusPart.Contains("\nnested\n\nNEXUS-BOUNDARY-",StringComparison.Ordinal)&&
                !focusPart.Contains("README.md",StringComparison.Ordinal)&&!focusPart.Contains("hello",StringComparison.Ordinal)&&
                !focusMeta.Contains("README.md",StringComparison.Ordinal)&&!focusMeta.Contains("icon.ico",StringComparison.Ordinal)&&
                !focusPart.Contains("icon.ico",StringComparison.Ordinal)&&!focusMeta.Contains("hello",StringComparison.Ordinal),
                "Nexus focused TXT includes exact chosen bytes, no other paths/content or external reading claim");
            var ordered=offline.BuildFocusedAuditPack(["README.md","docs/note.txt"]);
            var reversed=offline.BuildFocusedAuditPack(["docs/note.txt","README.md"]);
            verify(ordered.Zip(reversed).All(x=>x.First.Name==x.Second.Name&&x.First.Bytes.SequenceEqual(x.Second.Bytes)),
                "Nexus focused TXT canonical order does not depend on selection order");
            Reject(()=>offline.BuildFocusedAuditPack([]),"Nexus focused TXT rejects empty selection");
            Reject(()=>offline.BuildFocusedAuditPack(null!),"Nexus focused TXT rejects absent collection");
            Reject(()=>offline.BuildFocusedAuditPack(new string[]{null!}),"Nexus focused TXT rejects null path");
            Reject(()=>offline.BuildFocusedAuditPack(["README.md","README.md"]),"Nexus focused TXT rejects duplicate paths");
            Reject(()=>offline.BuildFocusedAuditPack(["readme.md"]),"Nexus focused TXT requires exact case-sensitive paths");
            Reject(()=>offline.BuildFocusedAuditPack(["icon.ico"]),"Nexus focused TXT rejects excluded path");
            Reject(()=>offline.BuildFocusedAuditPack(["missing.txt"]),"Nexus focused TXT rejects unknown path");
            Reject(()=>offline.BuildFocusedAuditPack(Enumerable.Range(0,7).Select(x=>x+".txt").ToArray()),
                "Nexus focused TXT rejects above six files");
            var nearly=Read(Make(content:new string('q',31_900)),false);
            verify(nearly.SelectedBytes<32768,"Nexus focused TXT total-budget fixture has raw bytes within cap");
            Reject(()=>nearly.BuildFocusedAuditPack(["README.md"]),"Nexus focused TXT counts index and framing, rejects oversized whole export");
            var roomy=Read(Make(content:new string('q',28_000)),false).BuildFocusedAuditPack(["README.md"]);
            verify(roomy.Count==2&&roomy.Sum(x=>x.Bytes.Length)<=32768&&
                Encoding.UTF8.GetString(roomy[1].Bytes).Contains("\n"+new string('q',28_000)+"\nNEXUS-BOUNDARY-",StringComparison.Ordinal),
                "Nexus focused TXT fits complete near-limit source without truncation");
            var dirsBefore=Directory.GetFileSystemEntries(root).Length;
            Reject(()=>offline.ExportFocusedAuditPackReceipt(root,["docs/note.txt"],true,false),
                "Nexus focused TXT requires separate explicit focus consent");
            Reject(()=>offline.ExportFocusedAuditPackReceipt(root,["docs/note.txt"],false,true),
                "Nexus focused TXT requires review consent as well");
            Reject(()=>nearly.ExportFocusedAuditPackReceipt(root,["README.md"],true,true),
                "Nexus focused TXT rejects budget before creating any output");
            using(var preCancelled=new CancellationTokenSource()) {
                preCancelled.Cancel();
                bool cancelled=false;
                try {offline.ExportFocusedAuditPackReceipt(root,["docs/note.txt"],true,true,preCancelled.Token);}
                catch(OperationCanceledException){cancelled=true;}
                verify(cancelled,"Nexus focused TXT cancellation before export");
            }
            verify(Directory.GetFileSystemEntries(root).Length==dirsBefore,
                "Nexus focused TXT refused consent, budget and cancellation create no directory");
            string[] requested=["docs/note.txt"];
            var focusedReceipt=offline.ExportFocusedAuditPackReceipt(root,requested,true,true);
            requested[0]="README.md";
            NexusLocalContextArchive.VerifyAuditExportReceipt(focusedReceipt);
            verify(focusedReceipt.FocusPaths!.SequenceEqual(new[]{"docs/note.txt"})&&
                offline.AuditReceiptMatches(focusedReceipt,["docs/note.txt"])&&
                !offline.AuditReceiptMatches(focusedReceipt,requested)&&!offline.AuditReceiptMatches(focusedReceipt,null)&&
                !offline.AuditReceiptMatches(focusedReceipt,["icon.ico"])&&
                !offline.AuditReceiptMatches(focusedReceipt with{ReviewZipSha256=new string('b',64)},["docs/note.txt"])&&
                !offline.AuditReceiptMatches(focusedReceipt with{Identity=focusedReceipt.Identity with{Commit=new string('3',40)}},["docs/note.txt"])&&
                Directory.GetFiles(focusedReceipt.DirectoryPath).Length==2&&
                focus.All(x=>File.ReadAllBytes(Path.Combine(focusedReceipt.DirectoryPath,x.Name)).SequenceEqual(x.Bytes)),
                "Nexus focused TXT receipt freezes ZIP, commit/tree, exact scope and exported bytes; stale scope refused");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(focusedReceipt with{FocusPaths=new[]{"README.md"}}),
                "Nexus focused TXT recheck binds actual index paths to receipt");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(focusedReceipt with{FocusPaths=null}),
                "Nexus focused TXT recheck prevents treating focused as full archive");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(focusedReceipt with{FocusPaths=new string[]{null!}}),
                "Nexus focused TXT recheck rejects null receipt path");
            var indexPath=Path.Combine(focusedReceipt.DirectoryPath,focus[0].Name);
            void RefuseForgedIndex(byte[] bad,string label) {
                // Deliberately substitute both local bytes AND an in-memory
                // digest to exercise parser/scope validation rather than SHA mismatch.
                File.WriteAllBytes(indexPath,bad);
                var forged=focusedReceipt with{Files=new[]{
                    new NexusLocalContextArchive.AuditPacketReceipt(focus[0].Name,bad.Length,
                        Convert.ToHexString(SHA256.HashData(bad)).ToLowerInvariant()),
                    focusedReceipt.Files[1]}};
                try {Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(forged),label);}
                finally {File.WriteAllBytes(indexPath,focus[0].Bytes);}
            }
            RefuseForgedIndex(Encoding.UTF8.GetBytes("{"),"Nexus focused TXT rejects malformed index despite matching digest");
            RefuseForgedIndex(new byte[]{0x7b,0xff,0x7d},"Nexus focused TXT rejects invalid UTF-8 index despite matching digest");
            RefuseForgedIndex(Encoding.UTF8.GetBytes("{\"scope\":\"focused_owner_selection\","+focusMeta[1..]),
                "Nexus focused TXT rejects duplicate index property despite matching digest");
            RefuseForgedIndex(Encoding.UTF8.GetBytes("{\"unused\":"+new string('[',25)+"0"+new string(']',25)+","+focusMeta[1..]),
                "Nexus focused TXT rejects overly deep index despite matching digest");
            var fp=Path.Combine(focusedReceipt.DirectoryPath,focus[1].Name);
            var edited=focus[1].Bytes.ToArray();edited[^1]^=1;File.WriteAllBytes(fp,edited);
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(focusedReceipt),"Nexus focused TXT rejects same-length changed bytes");
            File.WriteAllBytes(fp,focus[1].Bytes);NexusLocalContextArchive.VerifyAuditExportReceipt(focusedReceipt);
            var crlf=Read(Make(content:"a\r\nb"),false).BuildAuditPack();
            verify(Encoding.UTF8.GetString(crlf[1].Bytes).Contains("\na\r\nb\nNEXUS-BOUNDARY-",StringComparison.Ordinal),
                "Nexus TXT preserves CRLF and absent final newline");
            Reject(()=>offline.BuildAuditPack(1024,1),"Nexus TXT rejects budget rather than silently dropping files");
            Reject(()=>Read(Make(content:new string('z',1_000_000)),false).BuildAuditPack(),
                "Nexus TXT rejects unfit file, no partial packet");
            // The archive hash is part of the production delimiter. Deliberately
            // inserting its own digest into a ZIP would require a hash fixed point;
            // exercise the exact production collision predicate directly instead.
            var artificialMarker=Encoding.ASCII.GetBytes("NEXUS-BOUNDARY-"+new string('a',64));
            verify(NexusLocalContextArchive.AuditBoundaryOccurs(
                Encoding.UTF8.GetBytes("prefix "+Encoding.ASCII.GetString(artificialMarker)+" suffix"),artificialMarker)&&
                !NexusLocalContextArchive.AuditBoundaryOccurs(Encoding.UTF8.GetBytes("ordinary text"),artificialMarker),
                "Nexus TXT rejects the production boundary predicate on deliberate payload collision");
            var multipart=Read(Make(content:new string('a',2400),noteContent:new string('b',2400)),false);
            var mp= multipart.BuildAuditPack(4096,2);
            var mpAgain=multipart.BuildAuditPack(4096,2);
            verify(mp.Count==3&&mp.All(x=>x.Bytes.Length<=4096)&&
                mp.Zip(mpAgain).All(x=>x.First.Name==x.Second.Name&&x.First.Bytes.SequenceEqual(x.Second.Bytes)),
                "Nexus TXT deterministic complete multipart in a small bounded budget");
            using var mpIndex=JsonDocument.Parse(mp[0].Bytes);
            var mpFiles=mpIndex.RootElement.GetProperty("files").EnumerateArray().Where(x=>x.GetProperty("selected").GetBoolean()).ToArray();
            verify(mpFiles.Length==2&&mpFiles.Select(x=>x.GetProperty("packet").GetString()).Distinct().Count()==2&&
                mp[1].Name=="context-part-01.txt"&&mp[2].Name=="context-part-02.txt"&&
                Encoding.UTF8.GetString(mp[1].Bytes).Contains("\n"+new string('a',2400)+"\nNEXUS-BOUNDARY-",StringComparison.Ordinal)&&
                Encoding.UTF8.GetString(mp[2].Bytes).Contains("\n"+new string('b',2400)+"\nNEXUS-BOUNDARY-",StringComparison.Ordinal),
                "Nexus TXT multipart has every full original payload in exactly one mapped part");
            var exhausted=Read(Make(content:new string('c',1950),noteContent:new string('d',1950)),false);
            verify(exhausted.SelectedBytes==3900,"Nexus TXT exhaustion fixture fits raw data budget");
            Reject(()=>exhausted.BuildAuditPack(4096,1),"Nexus TXT framing exhausts max parts without silently dropping data");
            Reject(()=>offline.ExportAuditPack(root,false),"Nexus TXT requires explicit export consent");
            var txtReceipt=offline.ExportAuditPackReceipt(root,true);
            string txtExport=txtReceipt.DirectoryPath;
            NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt);
            verify(txtReceipt.FocusPaths is null&&offline.AuditReceiptMatches(txtReceipt,null)&&
                !offline.AuditReceiptMatches(txtReceipt,["README.md"])&&ip.GetProperty("scope").GetString()=="full_verified_local_archive",
                "Nexus TXT full local archive receipt remains distinct from focused handoff");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt with{FocusPaths=new[]{"README.md"}}),
                "Nexus TXT full archive cannot masquerade as focused");
            verify(txtReceipt.Identity==offline.Snapshot&&txtReceipt.Files.Count==2&&
                txtReceipt.Files.Zip(pack).All(x=>x.First.Name==x.Second.Name&&x.First.Bytes==x.Second.Bytes.Length&&
                x.First.Sha256==Convert.ToHexString(SHA256.HashData(x.Second.Bytes)).ToLowerInvariant()),
                "Nexus TXT receipt reflects exact identity and all exported bytes");
            int shellCalls=0;
            string shellStatus=NexusLocalContextShell.RequestOpen(txtReceipt,launch=>{
                shellCalls++;
                verify(launch.FileName==txtExport&&launch.UseShellExecute&&
                    launch.Arguments.Length==0&&launch.ArgumentList.Count==0,
                    "Nexus TXT shell handoff requests only the verified local folder");
                return null; // An existing Explorer instance may handle the request.
            });
            verify(shellCalls==1&&shellStatus=="Richiesta apertura al sistema; nessuna conferma di apertura, nessun invio.",
                "Nexus TXT null Process handle is a request, not an opening confirmation or a failure");
            NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt);
            var shellError=new InvalidOperationException("synthetic shell failure");
            bool propagated=false;
            try {
                NexusLocalContextShell.RequestOpen(txtReceipt,_=>throw shellError);
            } catch(InvalidOperationException ex) when(ReferenceEquals(ex,shellError)) { propagated=true; }
            verify(propagated,"Nexus TXT real shell exception propagates to existing receipt revocation");
            var partPath=Path.Combine(txtExport,pack[1].Name);
            var modified=pack[1].Bytes.ToArray();modified[0]^=1;File.WriteAllBytes(partPath,modified);
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt),"Nexus TXT handoff refuses same-length changed bytes");
            File.WriteAllBytes(partPath,pack[1].Bytes);
            var extraPath=Path.Combine(txtExport,"extra.txt");File.WriteAllText(extraPath,"extra");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt),"Nexus TXT handoff refuses extra files");
            File.Delete(extraPath);
            File.Delete(partPath);
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt),"Nexus TXT handoff refuses missing files");
            File.WriteAllBytes(partPath,pack[1].Bytes);
            Directory.CreateDirectory(txtExport+".incomplete");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt),"Nexus TXT handoff refuses incomplete sibling");
            Directory.Delete(txtExport+".incomplete");
            Reject(()=>NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt with{Files=txtReceipt.Files.Reverse().ToArray()}),
                "Nexus TXT handoff refuses noncanonical receipt order");
            NexusLocalContextArchive.VerifyAuditExportReceipt(txtReceipt);
            verify(Directory.GetFiles(txtExport).Length==2&&
                pack.All(x=>File.ReadAllBytes(Path.Combine(txtExport,x.Name)).SequenceEqual(x.Bytes))&&
                !Directory.Exists(txtExport+".incomplete"),
                "Nexus TXT fresh export includes exact packet bytes and index only");
            if(!OperatingSystem.IsWindows()) {
                string link=Path.Combine(root,"linked");Directory.CreateSymbolicLink(link,first);
                Reject(()=>offline.Export(link,true),"Nexus rejects symlink destination");
                Directory.Delete(link);
            }
            var sync=Path.Combine(root,"OneDrive");Directory.CreateDirectory(sync);
            Reject(()=>offline.Export(sync,true),"Nexus rejects known sync folder");
        } finally {Directory.Delete(root,true);}
    }
}
