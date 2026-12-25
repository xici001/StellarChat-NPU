using System.Security.Cryptography.X509Certificates;
namespace Aemeath;

// Some launchers hand off to a versioned UI. This relation is valid only for
// checking launcher state and selecting Start. It never adds a desktop grant.
internal static class LauncherIdentity {
    internal static bool ChildPath(string entry,string child){
        if(!Path.GetFileName(entry).Equals("launcher.exe",StringComparison.OrdinalIgnoreCase))return false;
        string relative=Path.GetRelativePath(Path.GetDirectoryName(entry),child);
        return Regex.IsMatch(relative,@"^(?:\d+(?:\.\d+){1,5}[\\/])?launcher(?:_main)?\.exe$",RegexOptions.IgnoreCase);
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    sealed class FileInfoNative {
        public uint Size=(uint)Marshal.SizeOf<FileInfoNative>();
        [MarshalAs(UnmanagedType.LPWStr)]public string Path;
        public nint Handle,Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    sealed class TrustData {
        public uint Size=(uint)Marshal.SizeOf<TrustData>();
        public nint Policy,Client;
        public uint UI=2,Revocation,Choice=1;
        public nint File;
        public uint State;
        public nint StateData,Url;
        public uint Flags=0x1000,Context;
        public nint Signature;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(nint hwnd,ref Guid action,[In,Out]TrustData data);
    static bool Trusted(string path){
        var action=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var file=new FileInfoNative{Path=path};
        var pointer=Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoNative>());
        try{
            Marshal.StructureToPtr(file,pointer,false);
            try{return WinVerifyTrust(-1,ref action,new TrustData{File=pointer})==0;}
            finally{Marshal.DestroyStructure<FileInfoNative>(pointer);}
        }finally{Marshal.FreeHGlobal(pointer);}
    }
    internal static bool SamePublisher(string entry,string child){
        try{
            if(!ChildPath(entry,child)||!AppCatalog.LocalExe(entry)||!AppCatalog.LocalExe(child))return false;
            if((File.GetAttributes(Path.GetDirectoryName(child))&FileAttributes.ReparsePoint)!=0)return false;
            using var a=File.Open(entry,FileMode.Open,FileAccess.Read,FileShare.Read);
            using var b=File.Open(child,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(!Trusted(entry)||!Trusted(child))return false;
            // This reads embedded Authenticode certificates from verified PE files.
            // X509CertificateLoader accepts certificate files, not signed executables.
#pragma warning disable SYSLIB0057
            using var one=X509Certificate.CreateFromSignedFile(entry);
            using var two=X509Certificate.CreateFromSignedFile(child);
#pragma warning restore SYSLIB0057
            return one.GetRawCertData().AsSpan().SequenceEqual(two.GetRawCertData());
        }catch{return false;}
    }
    internal static bool ClientWindow(string entry,string name,DesktopTarget window){
        var dir=Path.GetDirectoryName(entry);
        if(string.IsNullOrEmpty(dir)||string.IsNullOrEmpty(window.Executable)||AppCatalog.PathsEqual.Equals(entry,window.Executable))return false;
        var rel=Path.GetRelativePath(dir,window.Executable);
        if(Path.IsPathRooted(rel)||rel.StartsWith("..")||Regex.IsMatch(window.ProcessName,@"launch|setup|update|patch|crash|error|anti.?cheat",RegexOptions.IgnoreCase))return false;
        string title=AppCatalog.Normalize(window.Title);
        if(Regex.IsMatch(title,@"CRASH|FATALERROR|HASSTOPPEDWORKING|ERROR|错误|崩溃|闪退|已停止工作"))return false;
        return new[]{name,Path.GetFileName(dir)}.Any(label=>!AppCatalog.Generic(label)&&AppCatalog.Normalize(label).Length>=2&&
            (title.Contains(AppCatalog.Normalize(label),StringComparison.Ordinal)||AppCatalog.Normalize(window.ProcessName)==AppCatalog.Normalize(label)));
    }
}
