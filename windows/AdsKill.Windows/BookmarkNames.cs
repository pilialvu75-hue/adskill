using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AdsKill.Windows;

// Optional names use local sidecar files keyed by the exact immutable bookmark.
// The original TXT format is deliberately unchanged, including rollback.
internal sealed class BookmarkNames(string favoritesPath, string labelsDirectory)
{
    internal const int MaxTitleChars=120;
    private static readonly UTF8Encoding StrictUtf8=new(false,true);
    internal static string? Normalize(string? raw)
    {
        if(raw is null)return null;
        var title=raw.Trim();
        if(title.Length>MaxTitleChars||raw.Any(c=>char.IsControl(c)||
            char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            return null;
        try {_=StrictUtf8.GetByteCount(title);}catch(EncoderFallbackException){return null;}
        return title;
    }
    private bool Exists(string original)=>SavedSites.Page(original)==original&&
        new SavedSites(favoritesPath).Read().Contains(original,StringComparer.Ordinal);
    private string NamePath(string original)=>Path.Combine(labelsDirectory,
        Convert.ToHexString(SHA256.HashData(StrictUtf8.GetBytes(original)))+".txt");
    internal string? Get(string original)
    {
        if(!Exists(original))return null;
        string file=NamePath(original);
        if(!File.Exists(file))return null;
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(stream.Length>MaxTitleChars*4)throw new IOException("Nome del preferito non valido.");
        var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new IOException("Nome del preferito non valido.");
        string decoded;
        try {decoded=StrictUtf8.GetString(bytes);}catch(DecoderFallbackException ex){throw new IOException("Nome del preferito non valido.",ex);}
        var title=Normalize(decoded);
        if(title is null||title!=decoded)throw new IOException("Nome del preferito non valido.");
        return title.Length==0?null:title;
    }
    internal bool Set(string original,string raw)
    {
        var title=Normalize(raw);if(title is null||!Exists(original))return false;
        string file=NamePath(original);
        if(title.Length==0){Delete(file);return true;}
        Directory.CreateDirectory(labelsDirectory);
        string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {File.WriteAllText(temporary,title,StrictUtf8);File.Move(temporary,file,overwrite:true);}
        finally {if(File.Exists(temporary))File.Delete(temporary);}
        return true;
    }
    // Called before adding a URL again. A stale local title must never
    // be revived with a new explicitly saved bookmark.
    internal void Clear(string original)
    {
        if(SavedSites.Page(original)!=original)return;
        string file=NamePath(original);
        Delete(file);
    }
    private static void Delete(string file){try{File.Delete(file);}catch(DirectoryNotFoundException){}}
}
