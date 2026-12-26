namespace Aemeath;

internal partial class ChatWindow {
    // Map the spoken characters back to their original positions. Formatting
    // and skipped code stay in the report without entering the audio stream.
    sealed record Narration(string Text,List<int> Ends){
        internal string Caption(string body,int length){
            if(length>=Text.Length||Ends==null)return body;
            return length>0?body[..Ends[length-1]]:"";
        }
    }
    static Narration PrepareReport(WorkRequest job,string body){
        if(body.Length==0||body==NotGranted||body==NoShare||body==WorkHelp)return new("",null);
        if(job?.Verb=="命令")return new(body.StartsWith("执行成功")?"命令执行成功，输出已显示在对话中。":
            body.StartsWith("工作台 · 退出码")?"命令执行失败，请查看退出码和错误信息。":"命令未执行完毕，请查看提示。",null);
        if(job?.Verb is "MCP" or "插件" or "控件" or "窗口")return new("结果已显示在对话中。",null);
        if(job?.Desktop==true&&!job.Launch)body=body.Split('\n')[0];
        var skip=new bool[body.Length];
        void Omit(string pattern){
            foreach(Match m in Regex.Matches(body,pattern,RegexOptions.CultureInvariant))
                Array.Fill(skip,true,m.Index,m.Length);
        }
        Omit(@"(?s)(?:\x60{3}.*?(?:\x60{3}|\z)|~~~.*?(?:~~~|\z)|<think>.*?(?:</think>|\z))");
        Omit(@"(?m)^[ \t]*(?:[>{}|$]|[^\r\n]*\|.*\||PS |Traceback |at |DEBUG |INFO |WARN |ERROR |工具返回|已调用).*$");
        Omit(@"(?im)^.*(?:bearer\s+\S+|(?:api[_ -]?key|密码|口令|凭据|密钥|token)\s*[:=：]).*$");
        Omit(@"(?i)\(https?://[^)\n]*\)|https?://[^\s，。；！？]+|[a-z]:[\\/][^\n，。；！？]*");
        foreach(Match m in Regex.Matches(body,@"\x60([^\x60\n]*)\x60"))
            if(!Regex.IsMatch(m.Groups[1].Value,@"^\d+(?:[.:,]\d+)*$"))
                Array.Fill(skip,true,m.Index,m.Length);
        Omit(@"(?m)^[ \t]*([-*_])(?:[ \t]*\1){2,}[ \t]*\r?$");
        Omit(@"(?m)^[ \t]*(?:#+[ \t]*|[-*•][ \t]+|\d+[.)、][ \t]+)|\*\*|\x60");
        var spoken=new StringBuilder();
        var map=new List<int>();
        for(int i=0;i<body.Length;i++){
            if(skip[i]||body[i]=='\r')continue;
            if(char.IsWhiteSpace(body[i])&&(spoken.Length==0||char.IsWhiteSpace(spoken[^1])))continue;
            spoken.Append(body[i]);map.Add(i+1);
        }
        string words=spoken.ToString().TrimEnd();
        if(!words.Any(char.IsLetterOrDigit))return new("详细结果已显示在对话中。",null);
        return new(words,map);
    }
    static string ReportSpeech(WorkRequest job,string answer)=>PrepareReport(job,ReportBody(answer)).Text;
    Action<string> observeReport;
    bool AnnounceReport(WorkRequest request,string report,Action<string> render){
        if(!CanRead)return false;
        var voice=PrepareReport(request,report);
        if(voice.Text.Length==0)return false;
        if(preview)observeReport?.Invoke(voice.Text);
        var line=reading=new ReadAlong(part=>render(voice.Caption(report,part.Length)));
        line.Feed(voice.Text,true);
        _=ReadReplyAloud(line,opt.Current);
        return true;
    }
}
