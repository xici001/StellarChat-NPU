using System.Windows.Automation;
namespace Aemeath;

internal static partial class DesktopTools {
    static ushort KeyCode(string key){
        if(key.Length==1&&(key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9'))return key[0];
        if(Regex.IsMatch(key,@"^F([1-9]|1\d|2[0-4])$"))return (ushort)(111+int.Parse(key[1..]));
        if(Regex.IsMatch(key,@"^NUMPAD[0-9]$"))return (ushort)(96+key[^1]-'0');
        return key switch{
            "CTRL" or "CONTROL"=>17,"SHIFT"=>16,"ALT"=>18,"ENTER" or "RETURN" or "回车"=>13,
            "TAB" or "制表"=>9,"SPACE" or "空格"=>32,"LEFT" or "左"=>37,"UP" or "上"=>38,"RIGHT" or "右"=>39,"DOWN" or "下"=>40,
            "HOME"=>36,"END"=>35,"PAGEUP" or "PGUP"=>33,"PAGEDOWN" or "PGDN"=>34,
            "BACKSPACE" or "退格" or "BS"=>8,"INSERT" or "INS"=>45,"DELETE" or "DEL" or "删除"=>46,
            "CAPSLOCK"=>20,"NUMLOCK"=>144,"SCROLLLOCK"=>145,"APPS" or "MENU"=>93,"PAUSE"=>19,
            "MULTIPLY"=>106,"ADD"=>107,"SUBTRACT"=>109,"DECIMAL"=>110,"DIVIDE"=>111,
            ";" or "SEMICOLON"=>186,"=" or "PLUS"=>187,"," or "COMMA"=>188,"-" or "MINUS"=>189,"." or "PERIOD"=>190,
            "/" or "SLASH"=>191,"\u0060" or "BACKTICK"=>192,"["=>219,"\\" or "BACKSLASH"=>220,"]"=>221,"'" or "QUOTE"=>222,
            _=>throw new InvalidOperationException("不支持这个按键。可用字母、数字、方向键、F1–F24、常用功能键和 Ctrl / Alt / Shift 组合。Esc 用于停止。")
        };
    }
    internal static ushort[] Keys(string chord){
        var input=chord.Trim().ToUpperInvariant().Replace('＋','+');
        if(input.EndsWith("++"))input=input[..^1]+"PLUS";
        var keys=input.Split('+',StringSplitOptions.TrimEntries).Select(KeyCode).ToArray();
        if(keys.Length>4||keys.Distinct().Count()!=keys.Length||keys.SkipLast(1).Any(k=>k is not (16 or 17 or 18)))
            throw new InvalidOperationException("组合键请用 Ctrl+Shift+S 这样的格式。");
        if(keys.Contains((ushort)18)&&keys[^1] is 9 or 32 or 46)
            throw new InvalidOperationException("不能使用系统切换或安全快捷键。");
        return keys;
    }
    internal static (ushort[] Keys,int Count,int Duration) KeyArgs(string arg,bool hold){
        var m=Regex.Match(arg.Trim(),hold?@"^(.+?)\s+(\d+)(?:ms|毫秒)?$":@"^(.+?)(?:\s+(?:[x×])?(\d+))?$",RegexOptions.IgnoreCase);
        if(!m.Success)throw new InvalidOperationException("示例 /长按 Shift+A 500，时长为毫秒。");
        int n=1;
        if(m.Groups[2].Success&&(!int.TryParse(m.Groups[2].Value,out n)||n<1||n>(hold?3000:30)))throw new InvalidOperationException("按键重复次数为 1–30，长按为 1–3000 毫秒。");
        return (Keys(m.Groups[1].Value),hold?1:n,hold?n:0);
    }
    internal sealed record MouseAction(string Verb,string Target,string Button,ushort[] Mods,int Amount,int[] Points);
    internal static MouseAction ParseMouse(string verb,string arg){
        arg=arg.Trim();
        var prefix=Regex.Match(arg,@"^((?:(?:Ctrl|Control|Alt|Shift)\+)*)(?:(左键|右键|中键|侧键1|侧键2|left|right|middle|x1|x2)\s+)?(.+)$",RegexOptions.IgnoreCase);
        if(!prefix.Success)throw new InvalidOperationException("请提供目标。");
        string target=prefix.Groups[3].Value.Trim();
        var mods=prefix.Groups[1].Length==0?Array.Empty<ushort>():Keys(prefix.Groups[1].Value.TrimEnd('+'));
        string button=prefix.Groups[2].Value.ToLowerInvariant() switch{
            "右键" or "right"=>"right","中键" or "middle"=>"middle","侧键1" or "x1"=>"x1","侧键2" or "x2"=>"x2",
            _=>verb switch{"右击"=>"right","中击"=>"middle","后退键"=>"x1","前进键"=>"x2",_=>"left"}
        };
        int[] points=null;
        int amount=verb switch{"双击"=>2,"三击"=>3,_=>1};
        if(verb=="拖动")points=Numbers(target,4);
        else if(verb=="相对移动"){
            var values=Regex.Split(target,@"[，,\s]+");
            if(values.Length!=2||values.Any(x=>!int.TryParse(x,out int n)||n is < -4096 or >4096))
                throw new InvalidOperationException("相对移动请给出两个像素偏移量，例如 -30 50。");
            points=values.Select(int.Parse).ToArray();
        }else if(verb is "滚动" or "横滚"){
            var values=Regex.Split(target,@"[，,\s]+",RegexOptions.None);
            if(values.Length is not (1 or 3)||!int.TryParse(values[0],out amount)||amount==0||amount< -ToolContract.MaxScroll||amount>ToolContract.MaxScroll)
                throw new InvalidOperationException("滚动量为 -10 到 10，可在后面加坐标。正数向下或向右。");
            target=values.Length==1?"500 500":values[1]+" "+values[2];
        }else if(verb=="按住"){
            int split=target.LastIndexOf(' ');
            if(split<=0||!int.TryParse(target[(split+1)..],out amount)||amount is <1 or >3000)
                throw new InvalidOperationException("示例 /按住 左键 500 500 800，时长为 1–3000 毫秒。");
            target=target[..split].Trim();
        }else if(verb is not ("点击" or "双击" or "三击" or "右击" or "中击" or "后退键" or "前进键" or "移动"))
            throw new InvalidOperationException("未知鼠标操作。");
        return new(verb,target,button,mods,amount,points);
    }
    static Input Keyboard(ushort code,bool up=false,bool unicode=false){
        bool extended=!unicode&&code is >=33 and <=40 or 45 or 46 or 93 or 111 or 144;
        return new(){Type=1,Data=new(){Key=new(){Code=unicode?(ushort)0:code,Scan=unicode?code:(ushort)0,Flags=(up?2u:0u)|(unicode?4u:0u)|(extended?1u:0u)}}};
    }
    static Input Pointer(uint flags,int data=0)=>new(){Data=new(){Mouse=new(){Flags=flags,Data=unchecked((uint)data)}}};
    static Input Button(string name,bool up)=>name switch{
        "left"=>Pointer(up?4u:2u),"right"=>Pointer(up?16u:8u),"middle"=>Pointer(up?64u:32u),
        "x1"=>Pointer(up?256u:128u,1),"x2"=>Pointer(up?256u:128u,2),_=>throw new InvalidOperationException()
    };
    static void Send(params Input[] packets){
        if(packets.Length>0&&SendInput((uint)packets.Length,packets,Marshal.SizeOf<Input>())!=packets.Length)
            throw new InvalidOperationException("Windows 拒绝了输入。请检查目标窗口权限。");
    }
    internal static async Task<string> Perform(DesktopTarget target,WorkRequest req,CancellationToken ct){
        var (verb,arg)=req;
        if(verb=="控件")return await Observe(target,ct);
        if(arg=="")throw new InvalidOperationException("请补充目标、按键或文字。");
        bool keyboard=verb is "输入" or "按键" or "长按";
        var mouse=keyboard?null:ParseMouse(verb,arg);
        var key=keyboard&&verb!="输入"?KeyArgs(arg,verb=="长按"):default;
        if(verb=="输入"&&(arg.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t'))||arg.Length>1200))
            throw new InvalidOperationException("一次最多输入 1200 字，支持换行和制表符。");
        ct.ThrowIfCancellationRequested();
        var start=Frame(target);
        if(HigherPermission(target))throw new InvalidOperationException("目标程序的 Windows 权限更高，无法发送鼠键操作。请手动完成这一步。");
        nint foreground=GetForegroundWindow();
        var previousApp=target.Previous;target.Previous=null;
        if(foreground!=target.Handle){
            GetWindowThreadProcessId(foreground,out int owner);
            if(owner!=Environment.ProcessId&&!(previousApp?.Handle==foreground&&Valid(previousApp)))throw new InvalidOperationException("前台窗口已改变，暂停桌面操作。");
            if(GetForegroundWindow()!=foreground)throw new InvalidOperationException("前台窗口已改变，暂停桌面操作。");
            SetForegroundWindow(target.Handle);
            await Task.Delay(220,ct);
        }
        var down=new List<ushort>();
        void Guard(){
            ct.ThrowIfCancellationRequested();
            foreach(ushort k in new ushort[]{27,16,17,18,91,92})
                if(!down.Contains(k)&&(GetAsyncKeyState(k)&0x8000)!=0)throw new InvalidOperationException("检测到停止键或修饰键，已停止。");
            if(GetForegroundWindow()!=target.Handle||!Same(start,Frame(target)))throw new InvalidOperationException("窗口失焦或移动，已停止。");
        }
        void CheckPoint(Point p){
            if(p.X<start.X||p.Y<start.Y||p.X>=start.X+start.W||p.Y>=start.Y+start.H||GetAncestor(WindowFromPoint(p),2)!=target.Handle)
                throw new InvalidOperationException("目标被遮挡或不属于已授权窗口。");
        }
        void Move(int x,int y){
            Guard();
            var point=new Point{X=start.X+x,Y=start.Y+y};CheckPoint(point);
            if(!SetCursorPos(point.X,point.Y)||!GetCursorPos(out var actual)||actual.X!=point.X||actual.Y!=point.Y)
                throw new InvalidOperationException("无法定位鼠标，操作已停止。");
            CheckPoint(actual);
        }
        async Task CheckFocus(){
            bool safe=await Task.Run(()=>{
                var focus=AutomationElement.FocusedElement;
                return focus!=null&&focus.Current.ProcessId==target.Pid&&!focus.Current.IsPassword;
            },ct).WaitAsync(TimeSpan.FromSeconds(3),ct);
            Guard();
            if(!safe)throw new InvalidOperationException("没有可确认的普通输入焦点。请先点击目标输入框。");
        }
        async Task WaitHeld(int duration){
            for(int ms=0;ms<duration;ms+=50){await Task.Delay(Math.Min(50,duration-ms),ct);Guard();}
        }
        void Press(ushort[] keys){
            foreach(var code in keys){Send(Keyboard(code));down.Add(code);}
        }
        void Release(){
            try{Send(down.AsEnumerable().Reverse().Select(k=>Keyboard(k,true)).ToArray());}
            finally{down.Clear();}
        }
        Guard();
        if(verb=="输入"){
            foreach(var line in Regex.Split(arg.ReplaceLineEndings("\n"),@"([\n\t])").Where(s=>s.Length>0)){
                if(line is "\n" or "\t"){
                    await CheckFocus();
                    // A line break or tab may move focus, so recheck before sending more input.
                    ushort code=(ushort)(line=="\n"?13:9);
                    Send(Keyboard(code),Keyboard(code,true));await Task.Delay(90,ct);
                }else{
                    foreach(var chunk in line.Chunk(48)){
                        await CheckFocus();
                        Send(chunk.SelectMany(c=>new[]{Keyboard(c,false,true),Keyboard(c,true,true)}).ToArray());
                        await Task.Delay(20,ct);
                    }
                }
            }
        }else if(keyboard){
            for(int n=0;n<key.Count;n++){
                await CheckFocus();
                try{Press(key.Keys);if(key.Duration>0)await WaitHeld(key.Duration);}
                finally{Release();}
                if(n+1<key.Count)await Task.Delay(75,ct);
            }
        }else if(mouse.Verb=="相对移动"){
            if(!GetCursorPos(out var current))throw new InvalidOperationException("无法读取光标位置。");
            CheckPoint(current);
            Move(current.X-start.X+mouse.Points[0],current.Y-start.Y+mouse.Points[1]);
        }else{
            int X(int i)=>ToolContract.ToPixel(mouse.Points[i],start.W);
            int Y(int i)=>ToolContract.ToPixel(mouse.Points[i],start.H);
            if(verb=="拖动")Move(X(0),Y(1));
            else{
                var previous=target.Last;
                bool coordinate=Regex.IsMatch(mouse.Target,@"^\d+[，,\s]+\d+$");
                if(!coordinate){
                    await Observe(target,ct);
                    if(mouse.Target.StartsWith('#')&&(!Same(previous,target.Last)||!previous.Controls.SequenceEqual(target.Last.Controls)))
                        throw new InvalidOperationException("请先用 /控件 获取当前编号，控件变化后需要重新观察。");
                    if(!Same(start,target.Last))throw new InvalidOperationException("窗口布局发生变化，请重试。");
                }
                var pos=Locate(mouse.Target,coordinate?start:target.Last);
                Move(pos.X,pos.Y);
            }
            Guard();
            try{
                Press(mouse.Mods);
                if(verb is "滚动" or "横滚")Send(Pointer(verb=="滚动"?0x800u:0x1000u,(verb=="滚动"?-120:120)*mouse.Amount));
                else if(verb is "按住" or "拖动"){
                    Send(Button(mouse.Button,false));
                    try{
                        if(verb=="按住")await WaitHeld(mouse.Amount);
                        else for(int i=1;i<=18;i++){
                            await Task.Delay(22,ct);
                            Move(X(0)+(X(2)-X(0))*i/18,Y(1)+(Y(3)-Y(1))*i/18);
                        }
                    }finally{Send(Button(mouse.Button,true));}
                }else if(verb!="移动"){
                    for(int i=0;i<mouse.Amount;i++){
                        Guard();
                        if(!GetCursorPos(out var actual))throw new InvalidOperationException("光标不可用。");
                        CheckPoint(actual);
                        Send(Button(mouse.Button,false),Button(mouse.Button,true));
                    }
                }
            }finally{Release();}
        }
        target.Last=null;await Task.Delay(180,ct);
        return $"{target.AppName}  ·  已发送{verb}操作。";
    }
}
