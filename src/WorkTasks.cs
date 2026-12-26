using Microsoft.Data.Sqlite;
namespace Aemeath;

internal enum WorkPermission { Ask, Workspace, Full }
internal enum Repeat { Once, Daily, Workdays, Weekly }
internal sealed record WorkTask(long Id,string Title,DateTime? Due,Repeat Cycle,bool Done,bool Notified){
    internal string When=>(Due?.ToString("MM/dd HH:mm")??"不提醒")+(Cycle switch{
        Repeat.Daily=>" · 每天",Repeat.Workdays=>" · 工作日",Repeat.Weekly=>" · 每周",_=>""
    })+(Notified&&!Done?" · 已提醒":"");
    internal string Label=>$"#{Id}  {Title}  ·  {When}";
}
internal static class WorkSchedule {
    internal static DateTime Next(DateTime time,Repeat repeat,DateTime now){
        if(repeat==Repeat.Once)return time;
        do {time=time.AddDays(repeat==Repeat.Weekly?7:1);}
        while(time<=now||repeat==Repeat.Workdays&&time.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        return time;
    }
    static int Numeric(string s){
        if(int.TryParse(s,out int n))return n;
        const string digits="零一二三四五六七八九";
        s=s.Replace('两','二');
        if(Regex.IsMatch(s,@"^零[一二三四五六七八九]$"))return digits.IndexOf(s[1]);
        if(s.Length==1&&s!="十")return digits.IndexOf(s[0]);
        if(!Regex.IsMatch(s,@"^[一二三四五六七八九]?十[一二三四五六七八九]?$"))return -1;
        int ten=s.IndexOf('十');
        return (ten==0?1:digits.IndexOf(s[0]))*10+(ten+1==s.Length?0:digits.IndexOf(s[ten+1]));
    }
    const string N=@"[0-9零一二两三四五六七八九十]{1,3}";
    static readonly Regex Relative=new(@"^(?<n>"+N+@"|半)\s*(?:(?:个)?(?<extra>半)?(?<u>小时)|(?<u>分钟|分|天|秒))(?:钟)?(?:之)?后");
    static readonly Regex Absolute=new(@"^(?<date>今天|明天|后天|每天|每个工作日|工作日|(?:每|下)?周[一二三四五六日天]|\d{4}-\d{1,2}-\d{1,2})?\s*(?<period>早上|上午|中午|下午|傍晚|晚上|今晚|明早|明晚|凌晨)?\s*(?<h>"+N+@")\s*(?:[:：](?<m>\d{1,2})(?!\d)|[点时](?:钟|(?<half>半)|(?<quarter>[一三13])刻|(?<m>"+N+@")分?)?)");
    static int ClockMinutes(Match match){
        string p=match.Groups["period"].Value;
        int h=Numeric(match.Groups["h"].Value),m=match.Groups["half"].Success?30:
            match.Groups["quarter"].Success?15*Numeric(match.Groups["quarter"].Value):match.Groups["m"].Success?Numeric(match.Groups["m"].Value):0;
        if(h<0||h>23||m<0||m>59)throw new InvalidOperationException("请核对时间，小时范围是 0 至 23，分钟范围是 0 至 59。");
        if(p is "晚上" or "明晚" or "今晚"&&h==12)h=24;
        else if(p is "下午" or "晚上" or "傍晚" or "明晚" or "今晚"&&h<12||p=="中午"&&h<11)h+=12;
        else if(p is "上午" or "早上" or "明早" or "凌晨"&&h==12)h=0;
        return h*60+m;
    }
    static double Duration(Match match){
        string raw=match.Groups["n"].Value;
        double count=raw=="半"?.5:Numeric(raw);
        if(count<=0||count>999)throw new InvalidOperationException("请给一个有效的提醒间隔。");
        if(match.Groups["extra"].Success){
            if(raw=="半")throw new InvalidOperationException("请核对提醒间隔。");
            count+=.5;
        }
        return count;
    }
    // Answering an explicit clock arithmetic question never creates a reminder.
    // No implied start time, dates, time zones or multi-step problems.
    static readonly Regex OffsetQuestion=new(@"^(?<op>再过|过|加上?|往后推|往前推|提前|减去?)?(?<amount>(?:"+N+@"|半)(?:个半?|半)?(?:小时|分钟|分))(?<after>之后|以后|后|之前|前)?(?:是|会是|到|等于)?(?:几点|什么时间|几时)(?:钟)?[呢呀啊]?[？?！!。，,]*(?:(?:请)?用24小时制(?:的数字)?(?:告诉我|回答|表示)?[。！!]?)?$");
    internal static string ClockAnswer(string prompt){
        if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>120||!Regex.IsMatch(prompt,"几点|什么时间|几时"))return null;
        var text=Regex.Replace(prompt,@"\s+","");
        text=Regex.Replace(text,@"^(?:如果|假如)?(?:现在(?:时间)?是?|从)?","");
        var start=Absolute.Match(text);
        if(!start.Success||start.Groups["date"].Success)return null;
        var rest=OffsetQuestion.Match(text[start.Length..].TrimStart('，',','));
        if(!rest.Success)return null;
        string op=rest.Groups["op"].Value,suffix=rest.Groups["after"].Value;
        if(op.Length==0&&suffix.Length==0||op.Length>0&&suffix.EndsWith("前"))return null;
        var span=Relative.Match(rest.Groups["amount"].Value+"后");
        if(!span.Success)return null;
        try{
            bool subtract=op is "提前" or "往前推" or "减" or "减去"||suffix.EndsWith("前");
            double delta=Duration(span)*(span.Groups["u"].Value=="小时"?60:1);
            if(delta!=Math.Floor(delta)||delta>1440)return null;
            int total=ClockMinutes(start)%1440+(int)delta*(subtract?-1:1);
            string day=total<0?"前一天":total>=1440?"次日":"";
            int result=(total+1440)%1440;
            return $"{day}{result/60:00}:{result%60:00}";
        }catch(InvalidOperationException){return null;}
    }
    // Only isolated, unambiguous clock math goes through this check. Never send
    // an unverified time to the voice queue or write it to the conversation.
    internal static string CheckedAnswer(string reply,string expected){
        if(expected==null)return reply;
        var digits=Regex.Matches(reply,@"(?<!\d)(?<hour>\d{1,2})\s*[:：]\s*(?<minute>\d{2})(?!\d)");
        string day=expected[..^5];
        bool consistentDay=day==""?!Regex.IsMatch(reply,"昨天|前一天|明天|次日|第二天|翌日|隔天|跨天"):reply.Contains(day);
        if(digits.Count==1&&consistentDay&&!Regex.IsMatch(reply,@"[0-9零一二两三四五六七八九十]\s*点")){
            string value=digits[0].Groups["hour"].Value.PadLeft(2,'0')+":"+digits[0].Groups["minute"].Value;
            if(value==expected[^5..])return reply;
        }
        return "算下来是"+(day==""?" ":day+" ")+expected[^5..]+"。";
    }
    internal static (string Title,DateTime Due,Repeat Cycle) Parse(string request, DateTime now){
        string text=Regex.Replace(request.Trim(),@"^(?:请|帮我|麻烦你|能不能|可以)?(?:帮我)?(?:在)?(?:设个提醒|设一个提醒|提醒我|提醒|叫我)?[：:，,\s]*","");
        text=Regex.Replace(text,@"^((?:每|下)?)星期(?=[一二三四五六日天])","$1周");
        var match=Relative.Match(text);
        DateTime due;
        Repeat repeat=Repeat.Once;
        if(match.Success){
            double count=Duration(match);
            due=match.Groups["u"].Value switch{"小时"=>now.AddHours(count),"天"=>now.AddDays(count),"秒"=>now.AddSeconds(count),_=>now.AddMinutes(count)};
        }else{
            match=Absolute.Match(text);
            if(!match.Success)throw new InvalidOperationException("要什么时候提醒你呢？试试「明天上午九点提醒我交周报」或「/提醒 30分钟后 休息」。");
            string d=match.Groups["date"].Value,p=match.Groups["period"].Value;
            int minutes=ClockMinutes(match);
            var day=now.Date;
            if(d.Contains('-')){
                if(!DateTime.TryParseExact(d,"yyyy-M-d",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out day))
                    throw new InvalidOperationException("日期无效，请用年-月-日。");
            }else if(d.Contains("周")){
                int weekday="日一二三四五六".IndexOf(d[^1]=='天'?'日':d[^1]);
                // “下周” always means the following Monday–Sunday calendar week.
                day=d.StartsWith("下")?day.AddDays(7-((int)day.DayOfWeek+6)%7+(weekday+6)%7):
                    day.AddDays((weekday+7-(int)day.DayOfWeek)%7);
                if(d.StartsWith("每"))repeat=Repeat.Weekly;
            }else if(d=="明天"||p is "明早" or "明晚")day=day.AddDays(1);
            else if(d=="后天")day=day.AddDays(2);
            else if(d=="每天")repeat=Repeat.Daily;
            else if(d.EndsWith("工作日"))repeat=Repeat.Workdays;
            due=day.AddMinutes(minutes);
            if(repeat==Repeat.Workdays&&due.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)due=Next(due,repeat,now);
            if(due<=now){
                if(d.Contains('-')||d=="今天"||p=="今晚")throw new InvalidOperationException("这个时间已经过了，请换一个未来时间。");
                due=Next(due,d.Contains("周")?Repeat.Weekly:repeat==Repeat.Workdays?repeat:Repeat.Daily,now);
            }
        }
        string title=Regex.Replace(text[match.Length..],@"^[，,。:：\s]*(?:(?:请|帮我)?(?:提醒我|通知我|叫我|提醒|喊我))?[，,。:：\s]*","").TrimEnd('。','！');
        if(title.Length==0)throw new InvalidOperationException("提醒的内容是什么？时间和事项请放在同一条消息里。");
        return (title,due,repeat);
    }
}

// Keep scheduled work independent of the conversation and its retention policy.
internal sealed class WorkTasks {
    readonly string profile;
    readonly string path;
    internal WorkTasks(string card){
        profile=card;path=Paths.D(@"memory\work.sqlite3");
        using var c=Open();using var q=Query(c,@"CREATE TABLE IF NOT EXISTS tasks(
            id INTEGER PRIMARY KEY AUTOINCREMENT,owner TEXT NOT NULL,title TEXT NOT NULL,
            due INTEGER,cycle INTEGER NOT NULL,done INTEGER DEFAULT 0,notified INTEGER DEFAULT 0);
            CREATE INDEX IF NOT EXISTS active_tasks ON tasks(owner,done,due);");
        q.ExecuteNonQuery();
    }
    SqliteConnection Open(){
        var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString());
        db.Open();return db;
    }
    SqliteCommand Query(SqliteConnection c,string sql,params (string Name,object Value)[] args){
        var q=c.CreateCommand();q.CommandText=sql;
        if(sql.Contains("$p"))q.Parameters.AddWithValue("$p",profile);
        foreach(var a in args)q.Parameters.AddWithValue("$"+a.Name,a.Value??DBNull.Value);
        return q;
    }
    internal List<WorkTask> List(bool done=false,DateTime? due=null){
        using var c=Open();
        using var q=Query(c,"SELECT id,title,due,cycle,done,notified FROM tasks WHERE owner=$p AND done=$d "+
            (due==null?"":"AND due<=$t AND notified=0 ")+"ORDER BY due IS NULL,due,id LIMIT 200",("d",done),("t",due?.Ticks));
        using var r=q.ExecuteReader();var result=new List<WorkTask>();
        while(r.Read())result.Add(new(r.GetInt64(0),r.GetString(1),r.IsDBNull(2)?null:new DateTime(r.GetInt64(2),DateTimeKind.Local),(Repeat)r.GetInt32(3),r.GetBoolean(4),r.GetBoolean(5)));
        return result;
    }
    internal List<long> Add(IEnumerable<string> titles,DateTime? due=null,Repeat repeat=Repeat.Once){
        using var c=Open();using var tx=c.BeginTransaction();
        var ids=new List<long>();
        foreach(string t in titles){
            if(string.IsNullOrWhiteSpace(t)||t.Length>300)throw new InvalidOperationException("每条待办需有内容，最多 300 字。");
            using var q=Query(c,@"INSERT INTO tasks(owner,title,due,cycle) VALUES($p,$title,$due,$cycle);SELECT last_insert_rowid();",
                ("title",t.Trim()),("due",due?.Ticks),("cycle",(int)repeat));
            q.Transaction=tx;ids.Add(Convert.ToInt64(q.ExecuteScalar()));
        }
        tx.Commit();return ids;
    }
    internal bool Change(long id,string verb,DateTime? when=null){
        string sql=verb switch{
            "完成"=>"UPDATE tasks SET done=1","恢复"=>"UPDATE tasks SET done=0",
            "稍后"=>"UPDATE tasks SET due=$t,notified=0,done=0",
            "删除"=>"DELETE FROM tasks",_=>throw new ArgumentException()
        };
        using var c=Open();using var q=Query(c,sql+" WHERE owner=$p AND id=$id",("t",when?.Ticks),("id",id));
        return q.ExecuteNonQuery()==1;
    }
    internal List<WorkTask> Due(DateTime now){
        var pending=List(false,now);
        if(pending.Count==0)return pending;
        using var c=Open();using var tx=c.BeginTransaction();
        var alerts=new List<WorkTask>();
        foreach(var item in pending){
            using var q=Query(c,@"UPDATE tasks SET due=$t,notified=$once WHERE owner=$p AND id=$id AND due=$old AND notified=0 AND done=0",
                ("t",WorkSchedule.Next(item.Due.Value,item.Cycle,now).Ticks),("once",item.Cycle==Repeat.Once),("id",item.Id),("old",item.Due.Value.Ticks));
            q.Transaction=tx;if(q.ExecuteNonQuery()==1)alerts.Add(item);
        }
        tx.Commit();return alerts;
    }
}
