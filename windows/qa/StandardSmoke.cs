using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
public static class StandardSmoke {
    [StructLayout(LayoutKind.Sequential)] struct SIDATTR { public IntPtr Sid; public uint Attr; }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct STARTUP {
        public int cb; public string Reserved,Desktop,Title;
        public int X,Y,XS,YS,XC,YC,Fill,Flags;
        public short Show,CbReserved; public IntPtr Reserved2,Input,Output,Error;
    }
    [StructLayout(LayoutKind.Sequential)] struct PROC { public IntPtr Process,Thread; public int ProcessId,ThreadId; }
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr h,out uint code);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr h,uint code);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr h,uint access,out IntPtr token);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool CreateRestrictedToken(IntPtr token,uint flags,uint disabled,
        ref SIDATTR deny,uint removed,IntPtr privileges,uint restricted,IntPtr sids,out IntPtr result);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool GetTokenInformation(IntPtr token,int info,out IntPtr value,uint size,out uint needed);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool SetTokenInformation(IntPtr token,int info,ref SIDATTR value,uint size);
    [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool CreateProcessAsUser(
        IntPtr token,string exe,StringBuilder args,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref STARTUP startup,out PROC process);
    static void Check(bool ok,string part) { if(!ok) throw new Win32Exception(Marshal.GetLastWin32Error(),part); }
    public static int Run(string exe,string cwd) {
        IntPtr original=IntPtr.Zero, limited=IntPtr.Zero, sidAddr=IntPtr.Zero, mediumAddr=IntPtr.Zero, linked=IntPtr.Zero;
        PROC p = new PROC();
        try {
            var sid=new SecurityIdentifier("S-1-5-32-544");
            byte[] binary=new byte[sid.BinaryLength];sid.GetBinaryForm(binary,0);
            sidAddr=Marshal.AllocHGlobal(binary.Length);Marshal.Copy(binary,0,sidAddr,binary.Length);
            var pair=new SIDATTR{Sid=sidAddr};
            Check(OpenProcessToken(GetCurrentProcess(),139,out original),"OpenProcessToken");
            var startup=new STARTUP{cb=Marshal.SizeOf(typeof(STARTUP))};
            var args=new StringBuilder("\""+exe+"\" --qa-browser");
            bool started=false;
            uint n;
            if (GetTokenInformation(original,19,out linked,(uint)IntPtr.Size,out n) && linked!=IntPtr.Zero) {
                using (var id=new WindowsIdentity(linked)) {
                    if (!(new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator))) {
                        Console.WriteLine("Trying genuine linked standard token");
                        started=CreateProcessAsUser(linked,exe,args,IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,cwd,ref startup,out p);
                        if (!started) Console.WriteLine("Linked token launch unavailable: "+Marshal.GetLastWin32Error());
                    }
                }
            }
            if (!started) {
                Check(CreateRestrictedToken(original,1,1,ref pair,0,IntPtr.Zero,0,IntPtr.Zero,out limited),"CreateRestrictedToken");
                var medium=new SecurityIdentifier("S-1-16-8192");
                byte[] mediumBytes=new byte[medium.BinaryLength];medium.GetBinaryForm(mediumBytes,0);
                mediumAddr=Marshal.AllocHGlobal(mediumBytes.Length);Marshal.Copy(mediumBytes,0,mediumAddr,mediumBytes.Length);
                var label=new SIDATTR{Sid=mediumAddr,Attr=0x20};
                Check(SetTokenInformation(limited,25,ref label,(uint)(Marshal.SizeOf(typeof(SIDATTR))+mediumBytes.Length)),"Set medium integrity");
                Console.WriteLine("Using restricted Medium-integrity token");
                args=new StringBuilder("\""+exe+"\" --qa-browser");
                Check(CreateProcessAsUser(limited,exe,args,IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,cwd,ref startup,out p),"CreateProcessAsUser");
            }
            uint wait=WaitForSingleObject(p.Process,120000);
            if(wait!=0) { TerminateProcess(p.Process,9); throw new Exception("Limited UI wait result "+wait); }
            uint code;Check(GetExitCodeProcess(p.Process,out code),"GetExitCodeProcess");
            return (int)code;
        } finally {
            if(p.Thread!=IntPtr.Zero)CloseHandle(p.Thread);
            if(p.Process!=IntPtr.Zero)CloseHandle(p.Process);
            if(linked!=IntPtr.Zero)CloseHandle(linked);
            if(mediumAddr!=IntPtr.Zero)Marshal.FreeHGlobal(mediumAddr);
            if(limited!=IntPtr.Zero)CloseHandle(limited);
            if(original!=IntPtr.Zero)CloseHandle(original);
            if(sidAddr!=IntPtr.Zero)Marshal.FreeHGlobal(sidAddr);
        }
    }
}