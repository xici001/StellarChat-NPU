using System.Drawing;
using System.Drawing.Imaging;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
namespace Aemeath;

internal static partial class DesktopTools {
    [DllImport(User)]static extern bool ShowWindowAsync(nint handle,int state);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool OpenProcessToken(Microsoft.Win32.SafeHandles.SafeProcessHandle process,uint access,
        out Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool GetTokenInformation(Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token,int info,out int elevated,int size,out int length);
    // Query only. The assistant never changes privileges or relaunches itself.
    static bool? Elevated(int pid){
        using var process=OpenProcess(0x1000,false,pid);
        if(process.IsInvalid||!OpenProcessToken(process,8,out var token))return null;
        using(token)return GetTokenInformation(token,20,out int value,sizeof(int),out int length)&&length==sizeof(int)?value!=0:null;
    }
    internal static bool HigherPermission(DesktopTarget target)=>Elevated(target.Pid)==true&&Elevated(Environment.ProcessId)!=true;
    internal static async Task<bool> BringForward(DesktopTarget target,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(!target.SameInstance(Identify(target.Handle,false,true)))return false;
        nint front=GetForegroundWindow();
        if(front!=target.Handle){
            GetWindowThreadProcessId(front,out int owner);
            if(owner!=Environment.ProcessId&&owner!=target.Pid)return false;
        }
        if(IsIconic(target.Handle)){ShowWindowAsync(target.Handle,9);await Task.Delay(240,ct);}
        if(!Valid(target))return false;
        if(GetForegroundWindow()!=target.Handle)SetForegroundWindow(target.Handle);
        await Task.Delay(250,ct);
        return Valid(target)&&GetForegroundWindow()==target.Handle;
    }
    internal sealed record StartButton(string Name,int X,int Y,DesktopFrame Frame);
    internal static bool IsStartLabel(string name)=>Regex.Replace(name??"",@"\s+","").ToUpperInvariant() is "进入游戏" or "启动游戏" or "开始游戏" or "运行游戏" or "PLAY" or "STARTGAME" or "LAUNCHGAME";
    internal static StartButton OnlyStart(DesktopFrame frame){
        var matches=frame.Controls.Where(c=>c.Type=="Button"&&IsStartLabel(c.Name)).ToArray();
        return matches.Length==1?new(matches[0].Name,matches[0].X,matches[0].Y,frame):null;
    }
    internal static bool Agrees(StartButton a,StartButton b)=>a!=null&&b!=null&&Same(a.Frame,b.Frame)&&
        AppCatalog.Normalize(a.Name)==AppCatalog.Normalize(b.Name)&&Math.Abs(a.X-b.X)<=5&&Math.Abs(a.Y-b.Y)<=5;
    internal static async Task<(string Label,int X,int Y)?> ButtonText(Bitmap crop,CancellationToken ct){
        var engine=OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-Hans"))??
            OcrEngine.TryCreateFromUserProfileLanguages();
        if(engine==null)return null;
        int scale=Math.Min(3,(int)OcrEngine.MaxImageDimension/Math.Max(crop.Width,crop.Height));
        if(scale<1)return null;
        using var image=new Bitmap(crop.Width*scale,crop.Height*scale,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(image)){
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(crop,new Rectangle(0,0,image.Width,image.Height));
        }
        using var bytes=new MemoryStream();
        image.Save(bytes,ImageFormat.Png);
        using var mem=new InMemoryRandomAccessStream();
        using(var writer=new DataWriter(mem)){writer.WriteBytes(bytes.ToArray());await writer.StoreAsync();writer.DetachStream();}
        mem.Seek(0);
        var decoder=await BitmapDecoder.CreateAsync(mem);
        using var pixels=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore);
        ct.ThrowIfCancellationRequested();
        var result=await engine.RecognizeAsync(pixels);
        var matches=result.Lines.Where(l=>l.Words.Count>0&&IsStartLabel(l.Text)).ToList();
        if(matches.Count!=1)return null;
        var words=matches[0].Words;
        int x=(int)((words.Min(w=>w.BoundingRect.Left)+words.Max(w=>w.BoundingRect.Right))/(2*scale));
        int y=(int)((words.Min(w=>w.BoundingRect.Top)+words.Max(w=>w.BoundingRect.Bottom))/(2*scale));
        return (Regex.Replace(matches[0].Text,@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])",""),x,y);
    }
    // Only inspect the authorized launcher's visible action area. Never send images
    // or control text out of this process. Reject overlapping windows or changed UI.
    internal static async Task<StartButton> FindStart(DesktopTarget target,CancellationToken ct){
        var frame=Frame(target);
        if(GetForegroundWindow()!=target.Handle)return null;
        try{await Task.Run(()=>Inspect(target.Handle,frame,ct),ct).WaitAsync(TimeSpan.FromSeconds(4),ct);}
        catch(Exception ex) when(ex is UnauthorizedAccessException or COMException or System.Windows.Automation.ElementNotAvailableException){
            frame.Controls.Clear();
        }
        if(!Same(frame,Frame(target))||GetForegroundWindow()!=target.Handle)return null;
        if(frame.Controls.Any(c=>c.Type=="Button"&&IsStartLabel(c.Name)))return OnlyStart(frame);
        if(frame.W<320||frame.H<200||frame.W>7680||frame.H>4320)return null;
        int left=frame.W*64/100,top=frame.H*75/100;
        var area=new Rectangle(frame.X+left,frame.Y+top,frame.W-left-12,frame.H-top-16);
        ct.ThrowIfCancellationRequested();
        if(!Grab.Owns(target.Handle,area))return null;
        using var crop=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(crop))g.CopyFromScreen(area.Location,System.Drawing.Point.Empty,area.Size);
        var hit=await ButtonText(crop,ct);
        if(hit==null||GetForegroundWindow()!=target.Handle||!Same(frame,Frame(target))||!Grab.Owns(target.Handle,area))return null;
        return new(hit.Value.Label,hit.Value.X+left,hit.Value.Y+top,frame);
    }
    internal static async Task ClickStart(DesktopTarget target,StartButton expected,CancellationToken ct){
        var fresh=await FindStart(target,ct);
        ct.ThrowIfCancellationRequested();
        if(!Agrees(expected,fresh)||GetForegroundWindow()!=target.Handle||!Same(expected.Frame,Frame(target)))
            throw new InvalidOperationException("启动器内容已变化，没有点击。");
        int x=(int)Math.Clamp((expected.X+0.5)*1000/expected.Frame.W,0,999);
        int y=(int)Math.Clamp((expected.Y+0.5)*1000/expected.Frame.H,0,999);
        await Perform(target,new("点击",$"{x} {y}"),ct);
    }
}
