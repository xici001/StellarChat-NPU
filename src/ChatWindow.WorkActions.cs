using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    const string WorkHelp="点击左上角「助手模式」打开工作台，可设置工作目录和提醒。在输入框旁切换工具权限。\n"+
        "/今日　/待办 核对图纸　/完成 1\n/提醒 工作日九点 看日程\n/计划 准备项目评审\n"+
        "/找文件 *.docx　/搜索 交付时间\n/读取 会议.docx　/整理 会议.docx | 列出分工\n"+
        "/写入 便签.md | 正文\n/替换 便签.md | 原文 | 新文字\n/报告 周报.docx | 本周进度.txt\n/工作 用一句话描述需求\n/目录 文件夹路径\n"+
        "/命令 Get-Date　/联网 关键词　/网页 URL\n/浏览 URL　/知识库 关键词　/插件　/MCP\n"+
        "/打开应用 记事本　/启动游戏 游戏名\n/窗口　/选择软件 记事本　/控件　/点击 #1\n/输入 你好　/按键 Ctrl+A　/长按 A 500\n/滚动 3　/横滚 -2　/拖动 100 100 500 500\n/电脑 在记事本中输入你好";
    const string NotGranted="已取消这次操作。";
    static bool RequiresReview(WorkPermission mode,bool outside,bool voice)=>
        mode!=WorkPermission.Full&&(voice||mode==WorkPermission.Ask||outside);
    bool AllowAction(string desc,bool external=false)=>!RequiresReview(Permission,external,micReply)||
        Review($"{AccessLabels[(int)Permission]}  ·  {card.Name}\n\n{desc}\n\n允许这次操作吗？");
    async Task<string> WorkModel(string system,string input,TextBlock bubble,CancellationToken token,int limit=1000,string status=null){
        token.ThrowIfCancellationRequested();
        bubble.Text=status??(UsingApi?"正在等待 API 回复…":"正在用本地模型整理…");
        orb?.Tail(false);
        var lines=new List<Line>{new("system",system),new("user",input)};
        string result=await Reply(lines,null,token,false,limit,true,ThinkEnabled,bubble);
        token.ThrowIfCancellationRequested();
        result=Regex.Replace(result.Trim(),@"(?s)<think>.*?</think>","").Trim();
        if(result.Length==0)throw new InvalidOperationException("没有收到有效正文。");
        return Paths.Clip(result,16000);
    }
    string ModelLocation=>UsingApi?"发给 "+ApiOptions.Endpoint(opt.Api.Address).GetLeftPart(UriPartial.Authority)+" 的 "+opt.Api.Model:"交给本地模型";
    async Task<string> RunWork(WorkRequest request,TextBlock bubble,CancellationToken token,bool proposed=false,string question=null){
        if(!opt.AssistantMode||tasks==null)return "陪伴模式已暂停工作工具。";
        try{
            if(!proposed)bubble.Text="正在处理…";
            if(request.WindowView)return proposed?NotGranted:await ViewNamedWindow(request,question??request.Arg,bubble,token);
            if(!proposed&&request.Verb=="问答")return await AssistantText(request.Arg,bubble,token);
            if(request.Verb is "工作" or "电脑" or "助手"){
                if(proposed||request.Arg=="")return WorkHelp;
                return await RunAgent(request,bubble,token,Review);
            }
            string verb=request.Verb,arg=request.Arg;
            token.ThrowIfCancellationRequested();
            if(verb=="工作台")return WorkHelp;
            if((!proposed&&request.Query)||verb is "整理" or "报告")
                return await RunQuery(request,question??("/"+verb+" "+arg),bubble,token,Review,trace:true);
            if(request.Launch){
                if(proposed)return NotGranted;
                bool opened=false;
                string result=await RunLaunch(request,question,bubble,token,opened:_=>opened=true);
                return opened?"已调用  ·  "+request.Verb+"\n\n"+result:result;
            }
            if(request.Desktop){
                try{return await RunDesktop(request,proposed,token);}
                catch(Exception ex) when(ex is not OperationCanceledException){
                    return "工作台 · "+(ex is InvalidOperationException?Paths.Clip(ex.Message,240):"桌面操作未能完成，请检查窗口焦点和权限。");
                }
            }
            if(verb is "命令" or "联网" or "网页" or "浏览" or "关闭浏览器" or "知识库" or "插件" or "MCP")
                return await ExtraTool(request,proposed,token);
            if(proposed&&verb is ("目录" or "找文件" or "搜索" or "读取"))return await ReadLocal(request,false,token,Review);
            if(verb=="今日"||verb=="待办"&&arg.Length==0){
                if(!AllowAction("查看当前角色的待办清单"))return NotGranted;
                var open=tasks.List();
                if(open.Count==0)return "当前没有未完成的待办。";
                var today=open.Where(t=>t.Due?.Date<=DateTime.Today).ToArray();
                var other=open.Except(today).ToArray();
                string section(string label,WorkTask[] items)=>items.Length==0?"":"\n\n"+label+"\n"+string.Join("\n",items.Take(10).Select(t=>t.Label))+
                    (items.Length>10?"\n其余事项可在工作台查看。":"");
                return $"还有 {open.Count} 项待办，今天到期或逾期的有 {today.Length} 项。"+section("优先看这些",today)+section("接下来",other);
            }
            if(arg.Length==0)return WorkHelp;
            if(verb is "提醒" or "待办"){
                if(!AllowAction("新增"+verb+"\n"+arg))return NotGranted;
                return CreateTask(request);
            }
            if(verb is "完成" or "恢复" or "删除待办" or "稍后"){
                if(!long.TryParse(arg.TrimStart('#'),out long id))return "告诉我清单上的编号就好，例如「/完成 3」。";
                var item=tasks.List(verb=="恢复").Find(t=>t.Id==id);
                if(item==null)return "在这份清单里没找到这个编号。";
                if(verb=="稍后"&&item.Cycle!=Repeat.Once)return "为了保持原来的重复时间，请给这次另加一个单次提醒。";
                string action=verb=="删除待办"?"删除":verb,what=action=="稍后"?"10 分钟后提醒":action;
                if(verb=="完成"&&item.Cycle!=Repeat.Once)what="结束全部重复提醒";
                string desc=what+"\n"+item.Label;
                if(action=="删除"?!Review(desc,"从清单中删除？"):!AllowAction(desc))return NotGranted;
                if(!tasks.Change(id,action,verb=="稍后"?DateTime.Now.AddMinutes(10):null))return "这条待办已变更。";
                return verb=="完成"?"已完成待办。\n"+item.Title:"已安排"+what+"  ·  "+item.Title;
            }
            if(verb=="计划"){
                if(!AllowAction("将目标"+ModelLocation+"拆成待办，预览后再决定是否加入清单。\n"+arg,UsingApi))return NotGranted;
                var plan=await WorkModel("用中文将这个目标拆成 3 至 6 个具体、可执行、可核查的行动。每行只写一条，不加编号、序言、解释或总结。每条最多 60 字。",arg,bubble,token,550);
                var items=plan.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                    .Select(s=>Regex.Replace(s,@"^(?:[-*•]|\d+[.)、．])\s*","")).Where(s=>s.Length>0).Take(6).Select(s=>Paths.Clip(s,95)).ToList();
                if(items.Count==0)return "没能拆出合适的步骤，这次没有添加待办。";
                string steps=string.Join("\n",items.Select((t,i)=>$"{i+1}. {t}"));
                if(!Review(steps+"\n\n要把这些步骤加入待办吗？","计划预览"))return "先留一份计划草稿，清单没有变动。\n"+steps;
                var ids=tasks.Add(items);
                return "已将计划加入待办。\n"+string.Join("\n",items.Select((t,i)=>$"#{ids[i]}  {t}"));
            }
            if(!opt.WorkFiles)return "内置文件工具已关闭。请在工作台选择专用文件夹并勾选「启用内置文件工具」。";
            var space=new Workspace(opt.WorkFolder,Permission);
            if(verb=="替换"){
                var edit=arg.Split(new[]{'|','｜'},3,StringSplitOptions.TrimEntries);
                if(edit.Length!=3)return "请用「/替换 便签.md | 原文 | 新文字」。只替换唯一匹配的内容。";
                string path=space.Resolve(edit[0]);
                if(!AllowAction($"修改文本并将原件备份到同一目录\n{path}\n\n原文\n{edit[1]}\n\n改为\n{edit[2]}"))return NotGranted;
                var backup=await Task.Run(()=>space.ReplaceOnce(path,edit[1],edit[2]),token);
                return "已替换一处文字。原件备份在\n"+backup;
            }
            if(verb!="写入")return WorkHelp;
            var parts=arg.Split(new[]{'|','｜'},2,StringSplitOptions.TrimEntries);
            if(parts.Length!=2||parts[1]=="")return "请用「/写入 便签.txt | 正文」。";
            string dest=space.Resolve(parts[0],true);
            string body=parts[1];
            if(!AllowAction($"将新建文件，不覆盖原件。\n{dest}\n\n内容预览\n"+Paths.Clip(body,350)))return NotGranted;
            token.ThrowIfCancellationRequested();
            await Task.Run(()=>space.Write(dest,body),token);
            return "已新建文件\n"+dest;
        }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(OperationCanceledException){return "工作台 · 工具响应超时，已停止。";}
        catch(Exception ex){
            return "工作台 · "+(ex is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Xml.XmlException or TimeoutException
                ?Paths.Clip(ex.Message,280):"未完成这次操作（"+ex.GetType().Name+"）。请检查工具配置和授权。");
        }
    }
}
