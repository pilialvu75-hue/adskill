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
    private static Fixture Make(string change="",string content="hello\n") {
        byte[] readme=Encoding.UTF8.GetBytes(content),note=Encoding.UTF8.GetBytes("nested\n"),icon=[0xff,0];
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
