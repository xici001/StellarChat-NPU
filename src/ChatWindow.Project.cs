using System.Windows.Controls;
namespace Aemeath;
internal partial class ChatWindow {
    static bool LocalRead(WorkRequest r)=>r.IsFileRead;
    // Permission denials, changed scopes, user cancellation and write errors
    // are terminal. Only return actionable, non-sensitive read failures.
    static string RecoverableReadError(WorkRequest step,string result){
        if(!step.IsFileRead||!result.StartsWith("工作台 · ",StringComparison.Ordinal))return null;
        string issue=result["工作台 · ".Length..];
        if(issue.StartsWith("工作区没有这个文件"))return "FILE_NOT_FOUND  文件不存在。请列目录或查找文件，核实名称、扩展名与子目录，不能猜测正文。";
        if(issue.StartsWith("没有提取到可读正文"))return "EMPTY_FILE  没有可读文字。换用项目说明或其他相关文件，注明缺失。";
        if(issue.StartsWith("请选择常用文本"))return "UNSUPPORTED_FORMAT  文件格式不支持。请优先选择可读说明或源码。";
        if(issue.StartsWith("文件超过 12 MiB"))return "FILE_TOO_LARGE  超出读取上限。请改看说明、配置或较小的相关源码。";
        if(issue.StartsWith("工具响应超时"))return "READ_TIMEOUT  读取耗时过长。缩小查询范围或基于现有证据汇报。";
        return null;
    }
    static string AnalysisRoot(string goal){
        string path=WorkRequest.LocalPath(goal);
        // A trailing task after a space is not part of an unquoted folder name.
        if(path.Length>0&&!goal.Contains('"')&&!goal.Contains('“')&&!goal.Contains('「'))
            path=Regex.Replace(path,@"\s+(?:请|帮我|麻烦你)?(?:分析|梳理|解读|介绍|总结|看看|了解)(?:一下|下)?(?:这个|该|此)?(?:项目|工程|代码库|仓库|源码)[。！？ ]*$","").TrimEnd();
        if(path==""||!Path.IsPathFullyQualified(path)||WorkRequest.FileTask(goal))return null;
        string task=goal.Replace(path,"",StringComparison.Ordinal);
        if(!Regex.IsMatch(task,"项目|工程|代码库|仓库|源码")||
           !Regex.IsMatch(task,"分析|了解|介绍|梳理|看看|总结|解读|研究|评估|说明")||
           Regex.IsMatch(task,@"[A-Za-z]:[\\/]|修改|修复|创建|新建|生成|写入|编辑|删除|运行|执行|命令|保存|替换|迁移|复制|下载|联网|构建|打包"))return null;
        try{return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));}
        catch(Exception ex) when(ex is ArgumentException or NotSupportedException or IOException){return null;}
    }
    // Resolve paths in the user-named project, not in an unrelated working
    // directory. Workspace.Folder and ReadLocal still enforce all access checks.
    static WorkRequest ProjectRead(WorkRequest call,string root){
        if(!LocalRead(call))throw new InvalidOperationException("分析项目只允许查询目录和文件。");
        var parts=call.Arg.Split(new[]{'|','｜'},2,StringSplitOptions.TrimEntries);
        bool search=call.Verb is "搜索" or "找文件";
        string name=search&&parts.Length==1?".":parts[0].Trim('"','“','”','「','」');
        string full=Workspace.Folder(name,root,WorkPermission.Workspace);
        if(call.Verb=="读取"&&AppCatalog.PathsEqual.Equals(full,root))
            throw new InvalidOperationException("请选择项目中的文件。");
        return call with {Arg=full+(search?" | "+parts[^1]:"")};
    }
    static string ReadKey(WorkRequest call,string workspace){
        var parts=call.Arg.Split(new[]{'|','｜'},2,StringSplitOptions.TrimEntries);
        bool query=call.Verb is "搜索" or "找文件";
        string file=query&&parts.Length==1?".":parts[0].Trim('"','“','”','「','」');
        if(file=="")file=".";
        string path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(file,workspace));
        return call.Verb+"\n"+path.ToUpperInvariant()+(query?"\n"+parts[^1]:call.Verb=="读取"?"\n"+Math.Max(1,call.Offset)+"+"+(call.Limit==0?80:call.Limit):"");
    }
    async Task<string> SummarizeEvidence(string goal,List<string> observations,TextBlock bubble,CancellationToken ct,string interruption=null){
        // Everything here has already been approved for this model in this turn.
        // No tools are passed in this phase. In particular do not try a write again.
        ct.ThrowIfCancellationRequested();
        int budget=UsingApi?12000:6600;
        int per=Math.Clamp(budget/Math.Max(1,observations.Count),300,2000);
        var evidence=observations.Select((s,i)=>new{步骤=i+1,资料=ContextBudget.Extract(s,goal,per)});
        string prompt=JsonSerializer.Serialize(new{任务=goal,已核实的工具结果=evidence},Paths.Fmt);
        string system=AgentSystem+"\n本轮工具已结束。只输出给用户的最终报告，不得再请求工具或输出调用格式。"+
            "仅依据已获得的资料作答，标明证据和未核实项。"+
            (interruption==null?"分析项目时说明用途、主要模块、工作流程、风险和建议，并引用实际文件名。":
            "最后一步未完成，原因是"+interruption+"。程序会单独显示这条提示。汇总此前步骤能确认的部分，区分已知和未知，不推测失败步骤的输出，不宣称全部完成。多项结果可用 Markdown 表格。");
        try{
            string summary=AgentAnswer(await WorkModel(system,prompt,bubble,ct,2200,"正在汇总已取得的资料…"));
            if(!Regex.IsMatch(summary,@"^\s*(?:\x60{3}json\s*)?\{\s*""(?:Verb|Arg)""",RegexOptions.IgnoreCase))
                return summary;
            var parsed=WorkRequest.Proposal(summary);
            if(parsed.Verb=="答复"&&parsed.Arg!="")return parsed.Arg;
        }catch(InvalidOperationException){}
        catch(Exception ex) when(interruption!=null&&!ct.IsCancellationRequested&&
            ex is System.Net.Http.HttpRequestException or IOException or TimeoutException or OperationCanceledException or JsonException){}
        ct.ThrowIfCancellationRequested();
        return "已取得 "+observations.Count+" 份工具结果，但模型没有返回有效汇报。未重复执行操作。";
    }
}
