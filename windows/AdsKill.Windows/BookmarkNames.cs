using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AdsKill.Windows;

// Metadata operations are only called by FavoriteCatalog under the profile
// transaction lock. Legacy name files and the original TXT remain unchanged.
internal sealed class BookmarkNames(string labelsDirectory)
{
    internal const int MaxTitleChars=120;
    private static readonly UTF8Encoding StrictUtf8=new(false,true);
    internal static string? Normalize(string? raw)
    {
        if(raw is null)return null;
        var title=raw.Trim();
        if(title.Length>MaxTitleChars)return null;
        try {_=StrictUtf8.GetByteCount(raw);}catch(EncoderFallbackException){return null;}
        foreach(var rune in raw.EnumerateRunes())
            if(Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)return null;
        return title;
    }
    internal static string CropTileLabel(string label)
    {
        if(label.Length<=48)return label;
        int cut=47;
        if(char.IsHighSurrogate(label[cut-1])&&char.IsLowSurrogate(label[cut]))cut--;
        return label[..cut]+"…";
    }
    private string PathFor(string original,string suffix)=>Path.Combine(labelsDirectory,
        Convert.ToHexString(SHA256.HashData(StrictUtf8.GetBytes(original)))+suffix);
    private static string? Read(string file,int limit)
    {
        if(!File.Exists(file))return null;
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(stream.Length>limit)throw new IOException("Metadati del preferito non validi.");
        var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new IOException("Metadati del preferito non validi.");
        try {return StrictUtf8.GetString(bytes);}catch(DecoderFallbackException ex){throw new IOException("Metadati del preferito non validi.",ex);}
    }
    private void Write(string file,string value)
    {
        Directory.CreateDirectory(labelsDirectory);
        string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {File.WriteAllText(temporary,value,StrictUtf8);File.Move(temporary,file,overwrite:true);}
        finally {if(File.Exists(temporary))File.Delete(temporary);}
    }
    internal string? ReadNameLocked(string original)
    {
        var decoded=Read(PathFor(original,".txt"),MaxTitleChars*4);
        if(decoded is null)return null;
        var title=Normalize(decoded);
        if(title is null||title!=decoded)throw new IOException("Nome del preferito non valido.");
        return title.Length==0?null:title;
    }
    internal string? ReadRevisionLocked(string original)
    {
        var revision=Read(PathFor(original,".rev"),32);
        return revision is not null&&Guid.TryParseExact(revision,"N",out _)?revision:null;
    }
    internal string EnsureRevisionLocked(string original)
    {
        if(ReadRevisionLocked(original) is {} revision)return revision;
        return NewRevisionLocked(original);
    }
    internal string NewRevisionLocked(string original)
    {
        string revision=Guid.NewGuid().ToString("N");Write(PathFor(original,".rev"),revision);return revision;
    }
    internal void SetNameLocked(string original,string title)
    {
        string file=PathFor(original,".txt");
        if(Normalize(title)!=title)throw new IOException("Nome del preferito non valido.");
        if(title.Length==0)Delete(file);else Write(file,title);
    }
    // Must run under the same lock as whole create/remove sequence, not merely
    // individual writes. A new exact URL never inherits either name or revision.
    internal void ClearLocked(string original)
    {
        Delete(PathFor(original,".txt"));Delete(PathFor(original,".rev"));
    }
    private static void Delete(string file){try{File.Delete(file);}catch(DirectoryNotFoundException){}}
}
