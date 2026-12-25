namespace Aemeath;

// Parse user input once. Model answers, documents and reminders never enter this parser.
internal sealed record WorkRequest(string Verb,string Arg) {
    internal bool Private=>Verb is "找文件" or "搜索" or "读取" or "写入" or "替换" or "整理" or "报告" or "委托" or "工作";
    static readonly string[] Commands={"待办","提醒","完成","恢复","删除待办","稍后","今日","计划","找文件","搜索","读取","写入","替换","整理","报告","委托","工作","工作台"};
    static readonly Regex Lead=new(@"^(?:请|麻烦你|能不能|可以)?(?:帮我|给我)?(?:把)?\s*");
    internal static WorkRequest Parse(string msg){
        string text=msg.Trim();
        if(text.StartsWith('/')||text.StartsWith('／')){
            var cmd=Regex.Split(text[1..],@"[\s:：]+",RegexOptions.None);
            string name=cmd[0];
            return Commands.Contains(name)?new(name,text[(name.Length+1)..].TrimStart(' ',':','：','\n','\r','\t')):null;
        }
        var plain=Lead.Replace(text,"").TrimEnd('。','？','?','！');
        if(Regex.IsMatch(plain,@"^(?:看看|查看|列出|查一下)?(?:我|我的)?(?:今天|今日)?(?:有|还有)?(?:哪些|什么)?(?:待办|待办事项|待办任务)(?:清单|列表|吗|呢)?$|^今天还有什么要做的?$"))
            return new("今日","");
        var task=Regex.Match(plain,@"^(?:(?:新增|添加|新建|记下|加|记)(?:一?[条个项])?待办(?:事项)?[，,：:\s]*|待办[：:])(.+)$");
        if(task.Success)return new("待办",task.Groups[1].Value);
        var done=Regex.Match(plain,@"^(完成|恢复|删除)待办\s*#?(\d+)(?:号)?$");
        if(done.Success)return new(done.Groups[1].Value=="删除"?"删除待办":done.Groups[1].Value,done.Groups[2].Value);
        if(Regex.IsMatch(plain,@"^(?:在)?(?:提醒我|设个提醒|设一个提醒|(?:每|今天|明|后天|早上|今晚|周|工作日|上午|中午|下午|晚上|傍晚|[0-9零一二两三四五六七八九十半]).{0,21}?(?:提醒我|叫我|通知我))"))
            return new("提醒",plain);
        var file=Regex.Match(plain,@"^(找一下文件|查找文件|找文件|搜索文件内容|读取文件|总结文件|整理文件)[：:\s]*(.+)$");
        if(file.Success)return new(file.Groups[1].Value switch{"搜索文件内容"=>"搜索","读取文件"=>"读取","总结文件" or "整理文件"=>"整理",_=>"找文件"},file.Groups[2].Value);
        var goal=Regex.Match(plain,@"^(?:拆解任务|制定计划|拆一下任务)[：:\s]*(.+)$");
        return goal.Success?new("计划",goal.Groups[1].Value):null;
    }
    // A single constrained action from /工作. The user reviews the proposed action first.
    internal static WorkRequest Proposal(string json){
        try{
            json=json.Trim();
            if(json.StartsWith("```")&&json.EndsWith("```")&&json.IndexOf('\n') is int cut&&cut>0&&cut<json.Length-3)
                json=json[(cut+1)..^3].Trim();
            var item=JsonSerializer.Deserialize<WorkRequest>(json,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(item!=null&&Commands.Contains(item.Verb)&&item.Verb is not ("委托" or "工作" or "工作台" or "删除待办" or "恢复" or "替换")&&
               item.Arg!=null&&item.Arg.Length<=1150&&!item.Arg.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t')))
                return item;
        }catch(JsonException){}
        throw new InvalidOperationException("还没弄清你想做哪一步，没有执行。可以从工作台选一个示例。");
    }
}
