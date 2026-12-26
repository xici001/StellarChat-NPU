using System.Windows.Automation;

namespace Aemeath;

// In-process Windows implementation of the enabled subset of the DSH CUA window tools.
// Coordinate and button rules are derived from the licensed contract in ToolContract.cs.
internal sealed record DesktopTarget(nint Handle,int Pid,long Started,string Title,string ProcessName){
    internal string Executable{get;init;}
    internal string AppName=>DesktopTools.AppName(ProcessName);
    internal bool SameInstance(DesktopTarget other)=>other!=null&&Handle==other.Handle&&Pid==other.Pid&&Started==other.Started&&
        !string.IsNullOrEmpty(Executable)&&Executable.Equals(other.Executable,StringComparison.OrdinalIgnoreCase);
    internal bool Matches(string name)=>ProcessName.Equals(name,StringComparison.OrdinalIgnoreCase)||AppName.Equals(name,StringComparison.OrdinalIgnoreCase)||
        DesktopTools.Aliases(ProcessName).Contains(name,StringComparer.OrdinalIgnoreCase);
    public override string ToString()=>AppName+"  ·  "+Paths.Clip(Title,56);
    internal DesktopFrame Last;
    internal DesktopTarget Previous;
}
internal sealed record DesktopFrame(int X,int Y,int W,int H,List<DesktopControl> Controls);
internal sealed record DesktopControl(int Id,string Type,string Name,int X,int Y);
internal static partial class DesktopTools {
    [StructLayout(LayoutKind.Sequential)]struct Point{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int L,T,R,B;}
    [StructLayout(LayoutKind.Sequential)]struct Mouse{public int X,Y;public uint Data,Flags,Time;public nuint Extra;}
    [StructLayout(LayoutKind.Sequential)]struct Key{public ushort Code,Scan;public uint Flags,Time;public nuint Extra;}
    [StructLayout(LayoutKind.Explicit)]struct Payload{[FieldOffset(0)]public Mouse Mouse;[FieldOffset(0)]public Key Key;}
    [StructLayout(LayoutKind.Sequential)]struct Input{public uint Type;public Payload Data;}
    const string User="user32.dll";
    delegate bool Each(nint h,nint data);
    [DllImport(User)]static extern bool EnumWindows(Each f,nint data);
    [DllImport(User)]static extern bool IsWindowVisible(nint h);
    [DllImport(User)]static extern bool IsWindowEnabled(nint h);
    [DllImport(User)]static extern bool IsIconic(nint h);
    [DllImport(User)]static extern bool IsWindow(nint h);
    [DllImport(User)]static extern bool GetWindowRect(nint h,out Rect r);
    [DllImport(User)]static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport(User,CharSet=CharSet.Unicode)]static extern int GetWindowText(nint h,StringBuilder b,int n);
    [DllImport(User)]static extern bool SetForegroundWindow(nint h);
    [DllImport(User)]static extern nint GetForegroundWindow();
    [DllImport(User)]static extern nint WindowFromPoint(Point p);
    [DllImport(User)]static extern nint GetAncestor(nint h,uint flag);
    [DllImport(User)]static extern bool SetCursorPos(int x,int y);
    [DllImport(User)]static extern short GetAsyncKeyState(int key);
    [DllImport(User,SetLastError=true)]static extern uint SendInput(uint count,Input[] packets,int size);
    [DllImport(User)]static extern bool GetCursorPos(out Point point);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(nint h,int attribute,out int value,int length);
    internal static string[] Aliases(string name)=>name.ToLowerInvariant() switch{
        "notepad"=>["记事本","Windows 记事本"],"mspaint"=>["画图","Paint"],"calculatorapp" or "calculator"=>["计算器","calc"],
        "msedge"=>["Edge","微软浏览器","Microsoft Edge","Edge浏览器","微软Edge浏览器"],
        "chrome"=>["Chrome","谷歌浏览器","Google Chrome","Google浏览器","Chrome浏览器","Google Chrome浏览器","谷歌Chrome","谷歌Chrome浏览器"],
        "firefox"=>["Firefox","火狐浏览器","火狐","Mozilla Firefox","Firefox浏览器"],
        "code"=>["VS Code","Visual Studio Code","vscode"],"explorer"=>["文件资源管理器","资源管理器"],
        "excel"=>["Excel","表格"],"winword"=>["Word"],"powerpnt"=>["PowerPoint","PPT"],
        "wechat" or "weixin"=>["微信","WeChat"],"notepad++"=>["Notepad++"],_=>[]
    };
    internal static string AppName(string name)=>Aliases(name).FirstOrDefault()??name;
    [DllImport("kernel32.dll")]static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(
        Microsoft.Win32.SafeHandles.SafeProcessHandle handle,uint flags,StringBuilder text,ref uint length);
    static string ImagePath(int id){
        using var handle=OpenProcess(0x1000,false,id); // PROCESS_QUERY_LIMITED_INFORMATION
        if(handle.IsInvalid)return null;
        var name=new StringBuilder(2048);uint length=(uint)name.Capacity;
        return QueryFullProcessImageName(handle,0,name,ref length)?name.ToString():null;
    }
    static DesktopTarget Identify(nint h,bool own=false,bool minimized=false){
        if(!IsWindow(h)||!IsWindowVisible(h)||!IsWindowEnabled(h)||!minimized&&IsIconic(h))return null;
        if(DwmGetWindowAttribute(h,14,out int hidden,sizeof(int))==0&&hidden!=0)return null;
        GetWindowThreadProcessId(h,out int pid);
        if(pid<=0||pid==Environment.ProcessId&&!own)return null;
        var title=new StringBuilder(321);if(GetWindowText(h,title,title.Capacity)<1)return null;
        try{
            using var p=Process.GetProcessById(pid);
            if(p.ProcessName.ToLowerInvariant() is "credentialuibroker" or "consent" or "logonui" or "lockapp" or "winlogon")return null;
            string exe=ImagePath(pid);
            if(string.IsNullOrEmpty(exe)||exe.StartsWith(@"\\")||!Path.IsPathFullyQualified(exe))return null;
            return new(h,pid,p.StartTime.Ticks,title.ToString().ReplaceLineEndings(" "),p.ProcessName){Executable=Path.GetFullPath(exe)};
        }catch{return null;}
    }
    internal static List<DesktopTarget> Windows(bool includeMinimized=false){
        var result=new List<DesktopTarget>();
        EnumWindows((h,_)=>{var item=Identify(h,false,includeMinimized);if(item!=null)result.Add(item);return result.Count<120;},0);
        return result;
    }
    internal static bool Restored(DesktopTarget target)=>!IsIconic(target.Handle)&&Valid(target);
    internal static bool Valid(DesktopTarget target)=>target!=null&&target.SameInstance(Identify(target.Handle));
    static DesktopFrame Frame(DesktopTarget target){
        var current=Identify(target.Handle);
        if(!target.SameInstance(current)||!GetWindowRect(target.Handle,out var r)||r.R<=r.L||r.B<=r.T)
            throw new InvalidOperationException("目标窗口已关闭、最小化或变化。请重新选择。");
        return new(r.L,r.T,r.R-r.L,r.B-r.T,new());
    }
    static bool Same(DesktopFrame a,DesktopFrame b)=>a!=null&&a.X==b.X&&a.Y==b.Y&&a.W==b.W&&a.H==b.H;
    internal static List<DesktopControl> Inspect(nint handle,DesktopFrame frame,CancellationToken token){
        var root=AutomationElement.FromHandle(handle);
        var result=frame.Controls;var walker=TreeWalker.ControlViewWalker;
        var timer=Stopwatch.StartNew();int visited=0;
        void Walk(AutomationElement node,int depth){
            if(depth>10)return;
            for(var child=walker.GetFirstChild(node);child!=null;child=walker.GetNextSibling(child)){
                token.ThrowIfCancellationRequested();
                if(++visited>350||result.Count>=75||timer.ElapsedMilliseconds>2500)return;
                try{
                    var c=child.Current;
                    if(c.IsPassword||c.IsOffscreen||!c.IsEnabled)continue;
                    var rect=c.BoundingRectangle;
                    int x=(int)(rect.Left+rect.Width/2)-frame.X,y=(int)(rect.Top+rect.Height/2)-frame.Y;
                    if(rect.Width>1&&rect.Height>1&&x>=0&&y>=0&&x<frame.W&&y<frame.H){
                        var type=c.ControlType.ProgrammaticName.Replace("ControlType.","");
                        string name=type is "Edit" or "Document"?"":Paths.Clip(c.Name,60).ReplaceLineEndings(" ");
                        if(type is not ("Pane" or "Group" or "Window")&&(name.Length>0||type is "Edit" or "Document" or "Button"))
                            result.Add(new(result.Count+1,type,name,x,y));
                    }
                    if(c.ControlType!=ControlType.Edit&&c.ControlType!=ControlType.Document)Walk(child,depth+1);
                }catch(ElementNotAvailableException){}
            }
        }
        Walk(root,0);return result;
    }
    internal static async Task<string> Observe(DesktopTarget target,CancellationToken token){
        var frame=Frame(target);
        await Task.Run(()=>Inspect(target.Handle,frame,token),token).WaitAsync(TimeSpan.FromSeconds(6),token);
        if(!Same(frame,Frame(target)))throw new InvalidOperationException("窗口尺寸发生变化，请重新观察。");
        target.Last=frame;
        int X(DesktopControl c)=>Math.Clamp((int)(c.X*1000L/frame.W),0,999);
        int Y(DesktopControl c)=>Math.Clamp((int)(c.Y*1000L/frame.H),0,999);
        return $"{target}  ·  {frame.W} × {frame.H}\n"+(frame.Controls.Count==0?"此窗口没有暴露可识别的控件。":
            string.Join("\n",frame.Controls.Select(c=>$"#{c.Id} {c.Type} {c.Name} ({X(c)},{Y(c)})")));
    }
    internal static int[] Numbers(string text,int length){
        var values=Regex.Split(text.Trim(),@"[，,\s]+");
        if(values.Length!=length||values.Any(x=>!int.TryParse(x,out int n)||n<0||n>ToolContract.MaxPoint))throw new InvalidOperationException("请用窗口内的相对坐标，每个值为 0 至 999。");
        return values.Select(int.Parse).ToArray();
    }
    internal static (int X,int Y) Locate(string arg,DesktopFrame frame){
        if(Regex.IsMatch(arg,@"^\d+[，,\s]+\d+$")){
            var numbers=Numbers(arg,2);
            return (ToolContract.ToPixel(numbers[0],frame.W),ToolContract.ToPixel(numbers[1],frame.H));
        }
        var matches=frame.Controls.Where(c=>"#"+c.Id==arg||c.Name!=""&&c.Name.Equals(arg,StringComparison.OrdinalIgnoreCase)).ToList();
        if(matches.Count!=1)throw new InvalidOperationException("没有唯一匹配的控件。请用 /控件 查看后按编号点击。");
        return (matches[0].X,matches[0].Y);
    }
}
