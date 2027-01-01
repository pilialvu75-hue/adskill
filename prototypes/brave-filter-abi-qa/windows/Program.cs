using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class Native
{
    internal const byte Allow=0,BlockAd=1,DenyProtection=2;
    private const string Library="aivexus_brave_filter_prototype";
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_new")]
    private static extern nint New([In] byte[] rules,nuint ruleLength,[In] byte[] allow,nuint allowLength);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_decide")]
    internal static extern byte Decide(FilterHandle core,[In] byte[] source,nuint sourceLength,
        [In] byte[] target,nuint targetLength,byte resource,byte get,byte admitted);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_decide")]
    internal static extern byte DecideNull(nint core,nint source,nuint sourceLength,
        nint target,nuint targetLength,byte resource,byte get,byte admitted);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl,EntryPoint="adskill_filter_free")]
    internal static extern void Free(nint core);
    internal static FilterHandle Open(byte[] rules,byte[] allow)
    {
        nint raw=New(rules,(nuint)rules.Length,allow,(nuint)allow.Length);
        return new FilterHandle(raw);
    }
}
sealed class FilterHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    internal FilterHandle(nint value):base(true)=>SetHandle(value);
    protected override bool ReleaseHandle(){Native.Free(handle);return true;}
    internal byte Decide(string source,string target,byte resource=1,byte get=1,byte admitted=1)
    {
        if(IsClosed||IsInvalid)throw new ObjectDisposedException(nameof(FilterHandle));
        byte[] s=Encoding.UTF8.GetBytes(source),t=Encoding.UTF8.GetBytes(target);
        return Native.Decide(this,s,(nuint)s.Length,t,(nuint)t.Length,resource,get,admitted);
    }
}
static class Program
{
    private static byte[] Utf8(string s)=>Encoding.UTF8.GetBytes(s);
    private static void Verify(bool condition,string label)
    {
        if(!condition)throw new InvalidOperationException(label);
        Console.WriteLine("WIN_ABI_PASS "+label);
    }
    private static int Main(string[] args)
    {
        Verify(RuntimeInformation.ProcessArchitecture==Architecture.X64,"host_process_x64");
        if(args.Length!=1||!Path.IsPathFullyQualified(args[0])||!File.Exists(args[0])||
            Path.GetFileName(args[0])!="aivexus_brave_filter_prototype.dll")
            throw new InvalidOperationException("Exact local test library required");
        string path=Path.GetFullPath(args[0]);
        nint module=NativeLibrary.Load(path);
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,(name,_,_)=>{
            if(name!="aivexus_brave_filter_prototype")throw new DllNotFoundException(name);
            return module;
        });
        foreach(string symbol in new[]{"adskill_filter_new","adskill_filter_decide","adskill_filter_free"})
            Verify(NativeLibrary.TryGetExport(module,symbol,out _),"export_"+symbol);
        const string rules="||ads.example.net^$third-party,image,script,subdocument\n@@||ads.example.net/essential.png$image,third-party";
        const string source="https://reader.example.com/read/954",target="https://ads.example.net/banner.png";
        using(var handle=Native.Open(Utf8(rules),[])){
            Verify(!handle.IsInvalid,"open_opaque_handle");
            Verify(handle.Decide(source,target)==Native.BlockAd,"image_block");
            Verify(handle.Decide(source,target,6)==Native.BlockAd,"subdocument_block");
            Verify(handle.Decide(source,"https://ads.example.net/essential.png")==Native.Allow,"upstream_exception");
            Verify(handle.Decide(source,"https://ads.example.net/login")==Native.Allow,"protected_route_allow_ad_only");
            Verify(handle.Decide(source,target,1,1,0)==Native.DenyProtection,"existing_browser_gate");
            Verify(handle.Decide(source,target,99)==Native.Allow,"unsupported_type");
            Verify(handle.Decide(source,target,1,0)==Native.Allow,"non_get");
            Parallel.For(0,200,i=>{
                if(handle.Decide(source,target,(byte)(i%2==0?1:4))!=(i%2==0?Native.BlockAd:Native.Allow))
                    throw new InvalidOperationException("shared handle result");
            });
            Verify(true,"concurrent_safe_handle_queries");
            handle.Dispose();
            try {handle.Decide(source,target);throw new InvalidOperationException("closed handle was used");}
            catch(ObjectDisposedException){Verify(true,"closed_handle_rejected");}
        }
        using(var allowed=Native.Open(Utf8(rules),Utf8("https://reader.example.com"))){
            Verify(!allowed.IsInvalid&&allowed.Decide(source,target)==Native.Allow,"exact_origin_allowlist");
            Verify(allowed.Decide("https://other.example.com/",target)==Native.BlockAd,"no_allowlist_inheritance");
            Verify(allowed.Decide(source,target,1,1,0)==Native.DenyProtection,"allowlist_cannot_override_browser");
        }
        using(var invalid=Native.Open([0xff],[]))Verify(invalid.IsInvalid,"invalid_utf8_compile_rejected");
        using(var invalid=Native.Open(Utf8("||ads.example.net^$redirect=unsafe"),[]))
            Verify(invalid.IsInvalid,"unsupported_candidate_rejected");
        Verify(Native.DecideNull(0,0,nuint.MaxValue,0,nuint.MaxValue,0,0,0)==Native.DenyProtection,"null_engine_browser_denial");
        Verify(Native.DecideNull(0,0,0,0,0,1,1,1)==Native.Allow,"null_engine_ad_fail_open");
        Console.WriteLine("PASS: actual Windows x64 P/Invoke to opaque Brave-backed native ABI; closed synthetic data only.");
        // Process owns the module until after all SafeHandles are released.
        return 0;
    }
}
