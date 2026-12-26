using System.Windows;
using System.Windows.Controls;
namespace Aemeath;

internal partial class ChatWindow {
    AppCatalog appNames=new();
    Task<AppCatalog> indexTask;
    bool openingApp;
    readonly HashSet<string> customLabels=new(AppCatalog.PathsEqual);
    readonly List<string> testLaunches=new();
    async Task IndexApplications(CancellationToken ct,bool refresh=false){
        if(preview)return;
        if(indexTask==null||refresh&&indexTask.IsCompleted)indexTask=Task.Run(AppCatalog.Scan);
        appNames=await indexTask.WaitAsync(TimeSpan.FromSeconds(12),ct);
        foreach(string file in allowedApps.Keys.ToArray()){
            if(!customLabels.Contains(file))allowedApps[file]=appNames.Label(file,allowedApps[file]);
        }
    }
    static string BuiltIn(string requested)=>AppCatalog.Normalize(requested) switch{
        "记事本" or "NOTEPAD"=>"notepad.exe","计算器" or "CALC"=>"calc.exe","画图" or "MSPAINT"=>"mspaint.exe",_=>null
    };
    async Task<WorkRequest> PlanLaunch(WorkRequest goal,string original,TextBlock bubble,CancellationToken ct){
        string rule=(goal.WindowView?"按用户要求调用一次指定窗口截图工具，仅查看一帧。":"请调用一次启动工具。")+"参数只写用户指定的应用名，保留缩写，不能翻译或补全。禁止添加路径、命令、额外参数，不能自行改选其他软件。";
        // The candidate is only the portion of the user's own request identified locally.
        string input=original+"\n从原话提取的应用名候选（核对后原样填写） "+JsonSerializer.Serialize(goal.Arg,Paths.Fmt);
        WorkRequest call=null;
        if(UsingApi){
            var tool=goal.WindowView
                ?new ModelTool(goal.Verb=="打开并查看"?"open_and_view_window":"view_window",goal.Verb,"name",
                    (goal.Verb=="打开并查看"?"打开或切换到指定应用，":"仅查看已经打开的指定应用，")+"截取一次该窗口，不允许鼠键。只填应用名。")
                :new ModelTool("launch_application",goal.Verb,"name","按用户要求在本机启动指定应用。只传名称，程序将核对授权。");
            var native=new ModelTools(new[]{tool});
            try{
                await SendApi(new(){new("system",rule),new("user",input)},null,ct,native);
                call=native.Finish();
            }catch(ModelTools.Unsupported){}
            catch(InvalidOperationException ex) when(ex.Message==ModelTools.Missing){return null;}
        }
        if(call==null){
            var guide=rule+"\n你只有一个工具。只输出严格 JSON，格式 "+JsonSerializer.Serialize(new WorkRequest(goal.Verb,"用户指定的名称"),Paths.Fmt);
            var json=await WorkModel(guide,input,bubble,ct,160,"正在确认要启动的软件…");
            try{call=WorkRequest.Proposal(json);}catch(InvalidOperationException){return null;}
        }
        if(preview)observedLaunch=call;
        return SameLaunch(goal,call)?goal:null;
    }
    static bool SameLaunch(WorkRequest goal,WorkRequest call){
        if(goal==null||call==null||(!goal.Launch&&!goal.WindowView)||call.Verb!=goal.Verb||!AppCatalog.SafeName(goal.Arg))return false;
        string value=call.Arg.Trim(' ','《','》','“','”','「','」');
        if(goal.Verb=="启动游戏"&&value.StartsWith("游戏")&&!goal.Arg.StartsWith("游戏"))value=value[2..].Trim();
        if(goal.Verb=="启动游戏"&&value.EndsWith("游戏")&&!goal.Arg.EndsWith("游戏"))value=value[..^2].Trim();
        if(goal.Verb=="打开应用"&&value.EndsWith("启动器")&&!goal.Arg.EndsWith("启动器"))value=Regex.Replace(value,@"的?启动器$","").Trim();
        return AppCatalog.SafeName(value)&&AppCatalog.AppKey(value)==AppCatalog.AppKey(goal.Arg);
    }
    async Task<string> RunLaunch(WorkRequest goal,string question,TextBlock bubble,CancellationToken ct,string chosenFile=null,Action<DesktopTarget> bound=null,Action<DesktopTarget> opened=null){
        if(!opt.AssistantMode||exiting||!goal.Launch)return NotGranted;
        if(openingApp)return "正在启动另一个程序，请等这次操作结束。";
        if(!AppCatalog.SafeName(goal.Arg))return "请直接提供软件名，例如「打开记事本」或「/启动游戏 游戏名」。不能传入路径或启动参数。";
        openingApp=true;
        try{
            if(!string.IsNullOrWhiteSpace(question)&&!WorkRequest.Explicit(question)){
                if(UsingApi&&!AllowAction("将这条启动请求"+ModelLocation+"选择工具。不发送本机路径或软件名单。\n"+question,true))return NotGranted;
                bubble.Text="正在确认要启动的软件…";orb?.Tail(false);
                try{
                    if(await PlanLaunch(goal,question,bubble,ct)==null)
                        return $"模型没有给出匹配「{goal.Arg}」的启动指令，本次未执行。可以直接用「/{goal.Verb} {goal.Arg}」。";
                }catch(Exception ex) when(ex is not OperationCanceledException){
                    return $"模型暂时无法确认目标，未启动软件。你可以直接用「/{goal.Verb} {goal.Arg}」。";
                }
            }
            bubble.Text="正在查找 "+goal.Arg+"…";
            await IndexApplications(ct);
            ct.ThrowIfCancellationRequested();
            bool game=goal.Verb=="启动游戏";
            string builtin=BuiltIn(goal.Arg);
            // No desktop grant is created by starting a named program. A task
            // that continues with mouse or keyboard still requires that grant.
            bool launchOnly=!game&&bound==null;
            var hits=chosenFile==null?appNames.Resolve(goal.Arg,allowedApps,launchOnly||CanRequestApp):new[]{chosenFile};
            if(hits.Length>1)return $"找到多个名为「{goal.Arg}」的软件。请在桌面操作中为它们设不同的别名，或点对应的「启动」。";
            bool system=hits.Length==0&&builtin!=null&&!game;
            if(hits.Length==0&&!system){
                return $"还没有找到可启动的「{goal.Arg}」。请在「助手工作台 → 桌面操作 → 添加程序」选择它的 EXE，"+
                    $"再把别名设为「{goal.Arg}」。"+(!launchOnly&&FullMode?"自动操作只使用已授权的软件。":"");
            }
            string file=system?Path.Combine(Environment.SystemDirectory,builtin):hits[0];
            bool known=allowedApps.TryGetValue(file,out string label);
            if(!known&&!system&&!launchOnly&&!CanRequestApp)return BindHelp;
            if(!preview&&!AppCatalog.LocalExe(file))return "程序已移动或当前磁盘不可用，请检查位置后重新添加。";
            label??=appNames.Label(file,goal.Arg);
            string scope=game?"会核对启动窗口，必要时在本机识别窗口右下角的游戏按钮。不会发送画面或点击登录、更新和付费操作。":"仅打开或切换到这个应用，不传入命令行参数。";
            string grant=!launchOnly&&!known&&!system?"\n同意后，允许本次运行期间在此程序使用桌面工具。":"";
            string details=$"{goal.Verb}  ·  {label}\n{file}\n\n{scope}{grant}";
            if(launchOnly?!AllowAction(details+"\n本次启动不会授予鼠键权限。",true):
                !Review(details,known||system?"确认启动":"申请软件授权"))return NotGranted;
            ct.ThrowIfCancellationRequested();
            if(exiting||!opt.AssistantMode)return NotGranted;
            if(!launchOnly&&!known&&!system){allowedApps[file]=label;UpdateDesktopPanel();}
            if(preview){
                var candidate=SelectForLaunch(testTargets.Where(t=>AppCatalog.PathsEqual.Equals(file,t.Executable)),launchOnly);
                if(candidate!=null)opened?.Invoke(candidate);
                if(Granted(candidate)){desktopTarget=candidate;bound?.Invoke(candidate);}
                testLaunches.Add(file);
                return $"已打开「{label}」的测试窗口。";
            }
            bubble.Text="正在启动 "+label+"…";orb?.Tail(false);
            return await OpenAndCheck(file,label,game,system||launchOnly,bubble,ct,bound,opened);
        }catch(System.ComponentModel.Win32Exception ex){
            return ex.NativeErrorCode switch{
                1223=>"已取消系统启动请求。",740=>"程序需要由你在 Windows 中确认权限。",_=>"Windows 没能打开该程序。"+Paths.Clip(ex.Message,160)
            };
        }catch(InvalidOperationException ex){return "未继续启动。"+Paths.Clip(ex.Message,160);}
        catch(TimeoutException){return "等待启动器时超时。请检查窗口状态，避免重复启动。";}
        finally{openingApp=false;}
    }
    DesktopTarget SelectForLaunch(IEnumerable<DesktopTarget> options,bool openOnly){
        if(!openOnly)return ChooseLaunchWindow(options,desktopTarget);
        var matches=options.ToList();
        if(matches.Count<2)return matches.FirstOrDefault();
        // For an open/switch request, use the user's selection or the frontmost
        // restored window of the same verified executable. Never use this
        // preference to resolve a target for desktop input or silent capture.
        var selected=DesktopPicker.SelectedItem as DesktopTarget;
        return matches.FirstOrDefault(t=>t.SameInstance(selected))??
            matches.FirstOrDefault(t=>t.SameInstance(desktopTarget))??
            matches.FirstOrDefault(t=>preview||DesktopTools.Restored(t))??
            throw new InvalidOperationException("所有同名窗口都已最小化。请先还原要打开的窗口。");
    }
    static DesktopTarget ChooseLaunchWindow(IEnumerable<DesktopTarget> options,DesktopTarget selected){
        var matches=options.ToArray();
        if(matches.Length<=1)return matches.FirstOrDefault();
        return matches.FirstOrDefault(t=>t.SameInstance(selected))??
            throw new InvalidOperationException("这个程序有多个窗口。请先在桌面操作中选择一个具体窗口。");
    }
    async Task<string> OpenAndCheck(string file,string label,bool game,bool permitStart,TextBlock bubble,CancellationToken ct,Action<DesktopTarget> bound,Action<DesktopTarget> opened){
        bool Allowed()=>!exiting&&opt.AssistantMode&&(permitStart||allowedApps.ContainsKey(file));
        var verified=new Dictionary<string,bool>(AppCatalog.PathsEqual);
        bool launcher=Path.GetFileNameWithoutExtension(file).Equals("launcher",StringComparison.OrdinalIgnoreCase);
        bool launchUi=launcher||Path.GetFileNameWithoutExtension(file).Equals("launcher_main",StringComparison.OrdinalIgnoreCase);
        string root=launchUi&&!launcher?(await Task.Run(()=>appNames.SignedEntry(file),ct)??file):file;
        async Task<DesktopTarget> Find(IEnumerable<DesktopTarget> windows){
            var direct=new List<DesktopTarget>();
            var linked=new List<DesktopTarget>();
            foreach(var t in windows){
                if(AppCatalog.PathsEqual.Equals(t.Executable,file)){direct.Add(t);continue;}
                if(!launcher||!LauncherIdentity.ChildPath(file,t.Executable))continue;
                if(!verified.TryGetValue(t.Executable,out bool valid)){
                    valid=await Task.Run(()=>LauncherIdentity.SamePublisher(file,t.Executable),ct);
                    verified[t.Executable]=valid;
                }
                if(valid)linked.Add(t);
            }
            return SelectForLaunch(linked.Count>0?linked:direct,!game&&bound==null);
        }
        var all=DesktopTools.Windows(true);
        if(game&&launchUi&&all.Any(t=>LauncherIdentity.ClientWindow(root,label,t)))return $"「{label}」的游戏窗口已经打开，没有重复启动。";
        var target=await Find(all);
        if(!Allowed())return NotGranted;
        bool existing=target!=null;
        if(!existing){
            if(launchUi&&!launcher)return $"「{label}」的启动器窗口已经关闭。请在「添加程序」中选择安装目录里的 launcher.exe。";
            ct.ThrowIfCancellationRequested();
            if(!AppCatalog.LocalExe(file))return "未找到可运行的本机程序。";
            using var process=Process.Start(new ProcessStartInfo(file){WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=true});
            var watch=Stopwatch.StartNew();
            do{
                await Task.Delay(350,ct);
                if(!Allowed())return "已发出启动请求，后续操作已停止。";
                all=DesktopTools.Windows(true);
                if(game&&launcher&&all.Any(t=>LauncherIdentity.ClientWindow(file,label,t)))return $"已看到「{label}」的游戏窗口。";
                target=await Find(all);
                if(target!=null&&(!launcher||!AppCatalog.PathsEqual.Equals(target.Executable,file)||watch.ElapsedMilliseconds>=2200))break;
            }while(watch.Elapsed<TimeSpan.FromSeconds(14));
            if(target==null)return $"已向 Windows 发出「{label}」启动请求，暂未确认窗口。请检查托盘或系统提示。";
        }
        ct.ThrowIfCancellationRequested();
        if(!Allowed())return NotGranted;
        string result=existing?$"「{label}」已经打开。":$"已打开「{label}」。";
        if(launchUi)result=existing?$"「{label}」启动器已经打开。":$"已打开「{label}」启动器。";
        bool focused=await DesktopTools.BringForward(target,ct);
        if(game&&allowedApps.ContainsKey(file)&&DesktopTools.HigherPermission(target))
            return await WaitForGame(file,root,label,result+"启动器的 Windows 权限更高，请你在启动器点一次「进入游戏」。",true,bubble,ct);
        if(!focused)return result+"前台已切换，没有继续操作。";
        if(!Allowed())return result+"授权已改变，未继续操作。";
        opened?.Invoke(target);
        if(Granted(target)){desktopTarget=target;UpdateDesktopPanel();bound?.Invoke(target);}
        if(!game)return result;
        if(!allowedApps.ContainsKey(file))return result;
        try{
            bubble.Text="正在核对游戏启动按钮…";orb?.Tail(false);
            DesktopTools.StartButton button=null;
            for(int i=0;i<6&&button==null;i++){
                if(i>0)await Task.Delay(700,ct);
                if(!Allowed())return result+"授权已改变，未继续操作。";
                button=await DesktopTools.FindStart(target,ct);
            }
            if(button==null)return result+"没找到唯一可确认的启动按钮，已停下。";
            if(!Review($"在「{target.Title}」点击「{button.Name}」一次，启动游戏。\n{target.Executable}","确认启动游戏"))return result+"未点击启动按钮。";
            if(!allowedApps.ContainsKey(file)||!opt.AssistantMode||!await DesktopTools.BringForward(target,ct))return result+"没有继续操作。";
            await DesktopTools.ClickStart(target,button,ct);
            return await WaitForGame(file,root,label,$"已点击「{button.Name}」。",false,bubble,ct);
        }catch(Exception ex) when(ex is not OperationCanceledException){
            return result+"后续操作已停止。"+(ex is InvalidOperationException?Paths.Clip(ex.Message,160):"请检查启动器是否可见或正在更新。");
        }
    }
    async Task<string> WaitForGame(string file,string root,string label,string step,bool manual,TextBlock bubble,CancellationToken ct){
        bubble.Text=step+"正在等待游戏窗口…";orb?.Tail(false);
        // No clicks, screen capture or model requests while waiting for a manual handoff.
        var watch=Stopwatch.StartNew();
        DesktopTarget seen=null;
        while(watch.Elapsed<TimeSpan.FromSeconds(45)){
            await Task.Delay(850,ct);
            if(!allowedApps.ContainsKey(file)||!opt.AssistantMode||exiting)return step+"已停止等待。";
            var client=DesktopTools.Windows(true).FirstOrDefault(t=>LauncherIdentity.ClientWindow(root,label,t));
            if(client!=null&&client.SameInstance(seen))return $"已看到「{label}」的游戏窗口。登录交给你。";
            seen=client;
        }
        return manual?step+"暂未检测到游戏窗口。":step+"还没确认游戏窗口，可检查启动器或 Windows 提示。";
    }
}
