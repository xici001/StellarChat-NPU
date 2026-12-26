namespace Aemeath;

// Local, extractive summaries are recomputed from the live journal. Deleted and omitted rows
// cannot survive in a separate cache. No summarization call or additional model is required.
internal static class ContextBudget {
    static readonly Regex Salient=new(@"决定|约定|任务|不再|必须|不要|拒绝|同意|只允许|保留|目标|计划|喜欢|讨厌|名字|叫|记得|记住|希望|上次|已经|待办|下一步|改成|完成|进度|注意|错|失败|问题|风险|结论|版本|要求|偏好");
    static readonly Regex Detail=new(@"[a-zA-Z]:[\\/]|https?://|[\d]{2,}|[\w-]+\.(?:txt|md|docx|xlsx|pdf|exe|json)\b|[一二三四五六七八九十]+[点年月日]");
    static string[] Terms(string goal)=>Regex.Matches(goal,@"[\p{IsCJKUnifiedIdeographs}]{2}|[\da-zA-Z_-]{2,}")
        .Select(m=>m.Value).Distinct().Take(25).ToArray();
    static int Score(string s,string[] terms)=>(Salient.IsMatch(s)?4:0)+(Detail.IsMatch(s)?5:0)+
        3*terms.Count(t=>s.Contains(t,StringComparison.OrdinalIgnoreCase));
    static IEnumerable<string> Pieces(string text){
        foreach(string line in Regex.Split(text,@"(?<=[。！？!?\n])")){
            string s=line.Trim();
            for(int pos=0;pos<s.Length;pos+=155)yield return s.Substring(pos,Math.Min(155,s.Length-pos));
        }
    }
    internal static string Extract(string text,string goal,int limit){
        if(text.Length<=limit)return text;
        var terms=Terms(goal);
        var pieces=Pieces(text).Select((s,i)=>(text:s,index:i,rank:Score(s,terms))).ToList();
        var chosen=new SortedDictionary<int,string>();int left=limit-12;
        void Add((string text,int index,int rank) part){
            if(left<15||chosen.ContainsKey(part.index))return;
            string value=Paths.Clip(part.text,Math.Min(left-3,160));chosen[part.index]=value;left-=value.Length+3;
        }
        if(pieces.Count==0)return "";
        if(limit>=500){Add(pieces[0]);Add(pieces[^1]);}
        foreach(var part in pieces.OrderByDescending(p=>p.rank).ThenByDescending(p=>p.index)){Add(part);if(left<15)break;}
        return Paths.Clip(string.Join(" … ",chosen.Values),limit);
    }
    // Keep the complete line that maps a requested port or identifier to a
    // module. General words like "项目" otherwise crowd out the relevant row.
    internal static string TaskSummary(string body,string goal,int limit){
        if(body.Length<=limit)return body;
        var ids=Regex.Matches(goal,@"(?<!\d)\d{3,8}(?!\d)|[A-Za-z][A-Za-z0-9._-]{4,}")
            .Select(m=>m.Value).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToArray();
        if(ids.Length==0)return Extract(body,goal,limit);
        var numbers=ids.Where(id=>char.IsDigit(id[0])).ToHashSet();
        var rows=body.Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(line=>(line,number:numbers.Count>0&&Regex.Matches(line,@"\d+").Any(m=>numbers.Contains(m.Value))))
            .Where(x=>x.number||ids.Any(id=>!char.IsDigit(id[0])&&x.line.Contains(id,StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(x=>x.number).ThenByDescending(x=>x.line.Contains('|')).Take(2).Select(x=>x.line).ToArray();
        if(rows.Length==0)return Extract(body,goal,limit);
        var detail=Paths.Clip(string.Join("\n",rows),Math.Min(330,limit-75));
        string rest=body;
        foreach(string row in rows)rest=rest.Replace(row,"",StringComparison.Ordinal);
        return detail+"\n"+Extract(rest.Trim(),goal,limit-detail.Length-1);
    }
    internal static string History(IEnumerable<Turn> older,string question,int limit){
        var terms=Terms(question);
        var candidates=older.Where(t=>!t.Image).SelectMany(t=>new[]{(mine:true,text:t.User),(mine:false,text:t.Reply)}
            .SelectMany(pair=>Pieces(pair.text).Select(s=>(t.Id,t.At,pair.mine,text:s,rank:Score(s,terms)+(pair.mine?3:0)))))
            .Where(c=>c.text.Length>1).OrderByDescending(c=>c.rank).ThenByDescending(c=>c.Id).DistinctBy(c=>c.text);
        var kept=new List<(long id,string text)>();int length=0;
        foreach(var c in candidates){
            string line=c.At.ToString("MM-dd")+(c.mine?" 用户「":" 角色「")+Paths.Clip(c.text,120)+"」";
            if(length+line.Length+1>limit)continue;
            kept.Add((c.Id,line));length+=line.Length+1;
            if(kept.Count>=14||limit-length<16)break;
        }
        return string.Join("\n",kept.OrderBy(x=>x.id).Select(x=>x.text));
    }
    internal static string TaskInput(string goal,string tools,List<string> history,List<string> observations){
        var older=observations.Take(Math.Max(0,observations.Count-1)).Select((s,i)=>$"{i+1}. "+Extract(s,goal,240));
        var recent=observations.Count==0?"":Extract(observations[^1],goal,1900);
        return JsonSerializer.Serialize(new{目标=goal,工具=tools,已执行=history,前序结果摘要=older,最新观察=recent},Paths.Fmt);
    }
}
