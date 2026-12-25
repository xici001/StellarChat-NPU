namespace Aemeath;

// Only explicit user input reaches Parse. Observations and model output use the restricted step decoder.
internal sealed record WorkRequest(string Verb,string Arg) {
    internal bool Launch=>Verb is "打开应用" or "启动游戏";
    internal bool Query=>Verb is "目录" or "读取" or "搜索" or "找文件" or "知识库" or "联网" or "网页" or "浏览" or "整理" or "报告";
    internal bool Private=>Verb is not ("待办" or "提醒" or "今日" or "完成" or "稍后" or "恢复" or "删除待办");
    internal static readonly string[] Commands={"待办","提醒","完成","恢复","删除待办","稍后","今日","计划","目录","找文件","搜索","读取","写入","替换","整理","报告","工作","工作台",
        "命令","联网","网页","浏览","关闭浏览器","知识库","插件","MCP","选择软件","窗口","控件","点击","双击","三击","右击","中击","后退键","前进键","移动","相对移动","拖动","滚动","横滚","按住","输入","按键","长按","打开应用","启动游戏","电脑"};
    internal bool Desktop=>Verb is "选择软件" or "窗口" or "控件" or "点击" or "双击" or "三击" or "右击" or "中击" or "后退键" or "前进键" or "移动" or "相对移动" or "拖动" or "滚动" or "横滚" or "按住" or "输入" or "按键" or "长按" or "打开应用" or "启动游戏";
    static readonly Dictionary<string,string> Alias=new(StringComparer.OrdinalIgnoreCase){
        ["委托"]="工作",["助手"]="工作",["查看目录"]="目录",["文件夹"]="目录",["列目录"]="目录",["列文件"]="目录",
        ["搜索文件"]="找文件",["查正文"]="搜索",["读取文件"]="读取",["写入文件"]="写入",["执行命令"]="命令",["powershell"]="命令",
        ["联网搜索"]="联网",["上网"]="联网",["搜索网页"]="联网",["读取网页"]="网页",["后台浏览器"]="浏览",["浏览器"]="浏览",
        ["查知识库"]="知识库",["查资料"]="知识库",["鼠标"]="点击",["键盘"]="按键",["桌面"]="电脑",["右键"]="右击",["左键"]="点击",["中键"]="中击",["使用软件"]="选择软件",["申请软件"]="选择软件",["授权软件"]="选择软件",
        ["按住鼠标"]="按住",["横向滚动"]="横滚",["鼠标移动"]="移动",["组合键"]="按键",["拖拽"]="拖动",["启动"]="打开应用",["打开"]="打开应用",["启动应用"]="打开应用",["启动软件"]="打开应用",["打开游戏"]="启动游戏",["mcp"]="MCP"
    };
    static readonly Regex Lead=new(@"^(?:(?:你好呀?|您好|小星|请你|请|麻烦你|能不能|可以|帮我|帮忙|替我|给我|把)[，,\s]*)+");
    static readonly Regex PathToken=new(@"[""“「](?<p>[A-Za-z]:[\\/][^""”」\r\n]*)[""”」]|(?<p>[A-Za-z]:[\\/][^""“”「」\r\n]*?)(?=\s*(?:这个|这个目录|的)?(?:文件夹|目录|路径|里面|里有|下有|下都|下的|有哪些|有什么|有啥|，|,|[?？。！]|$))",RegexOptions.IgnoreCase);
    internal static string LocalPath(string input)=>PathToken.Match(input).Groups["p"].Value.Trim();
    internal static bool Explicit(string msg)=>msg.TrimStart().StartsWith('/')||msg.TrimStart().StartsWith('／');
    static readonly Regex StartVerb=new(@"^(?:(?:麻烦|麻烦你|小星|请|请你|能不能|你能不能|能否|你能否|你可不可以|可不可以|你可以|你能|可以|能|帮我|帮忙|给我|替我|为我|一下|现在|我想让你|我想|你好|你|再)[，,\s]*)*(?:(?:打开|启动|运行|开一下|开下|开启|拉起)(?:一下|下)?\s*(?<subject>.+)|把(?<subject>.+?)(?:给我)?(?:打开|启动|运行)(?:一下|下)?)$",RegexOptions.IgnoreCase|RegexOptions.NonBacktracking);
    internal static WorkRequest LaunchIntent(string text){
        text=Regex.Replace(text.Trim(),@"[？?。！!\s]+$","").Trim();
        text=Regex.Replace(text,@"^(?:(?:你好|小星|麻烦你|请你)[，,]\s*)+","");
        text=Regex.Replace(text,@"(?:可以吗|好不好|行不行|好吗|行吗|吗|么|呗|吧|呀|啊|嘛|呢)$","").TrimEnd();
        if(text.Length>180||Regex.IsMatch(text,@"(?:不要|不用|别再|别帮|暂不|先别|(?<!能)不能|不准|不想|无法|失败|不了|没反应|要多久|多久|多长时间|能玩吗|需要多久|是不是|为什么|的原因|卡住|闪退|崩溃|报错|错误|黑屏|出错|怎么|如何|教程|权限|是什么|会不会|是否|需要|提示|慢了|之后|然后|接着|并且|并将|顺便|再帮|而不|例如|假如|如果|命令|脚本|网页|网址|链接|文件夹|目录|搜索结果|点击|双击|按键|输入|登录|更新|安装|下载|[，,；;。\r\n])"))return null;
        var m=StartVerb.Match(text);
        if(!m.Success)return null;
        string name=m.Groups["subject"].Value.Trim();
        if(Regex.IsMatch(name,@"^(?:下|游戏|程序|软件|应用|工作台|助手模式|陪伴模式|麦克风|语音|朗读|看屏|记忆|思考|电脑|工具|网络|窗口|电脑上的游戏|电脑上的软件|一下)$"))return null;
        name=Regex.Replace(name,@"^(?:我?的?(?:这台)?电脑上(?:的)?|本机(?:上)?(?:的)?|桌面上(?:的)?)","").Trim();
        bool game=name.StartsWith("游戏")||name.EndsWith("游戏")||name.EndsWith("这款游戏");
        name=Regex.Replace(name,@"^(?:游戏|应用程序|应用|软件|程序)(?:中的|里的|：|:)?\s*","").Trim();
        name=Regex.Replace(name,@"(?:这款游戏|这个游戏|这个软件|这个应用|这款软件)$","").Trim();
        bool launcher=name.EndsWith("启动器");
        if(launcher)name=Regex.Replace(name,@"的?启动器$","").Trim();
        name=name.Trim('《','》','「','」','“','”','"',' ','【','】','\'');
        if(!AppCatalog.SafeName(name)||Regex.IsMatch(name,@"(?:\.(txt|pdf|docx?|xlsx?|md|json|png|lnk|bat|ps1|cmd)|时|后|的时候|没|不|了吗|呢)$|^(?:第|这个|那个|一[个下]|自动|指定|所有|运行|命令行|PowerShell\b|cmd\b)",RegexOptions.IgnoreCase))return null;
        return new(game&&!launcher?"启动游戏":"打开应用",name);
    }
    internal static WorkRequest Parse(string msg){
        string text=msg.Trim();
        if(Explicit(text)){
            var cmd=Regex.Match(text[1..],@"^[^\s:：]+").Value;
            var name=Alias.GetValueOrDefault(cmd,cmd);
            if(!Commands.Contains(name))return null;
            string arg=text[(cmd.Length+1)..].TrimStart(' ',':','：','\n','\r','\t');
            if(name is "打开应用" or "启动游戏"){
                if(name=="打开应用"&&arg.StartsWith("游戏")&&arg.Length>2){name="启动游戏";arg=arg[2..].Trim();}
                arg=arg.Trim('《','》','「','」','“','”','"',' ');
            }
            return new(name,arg);
        }
        var plain=Lead.Replace(text,"").TrimEnd('。','？','?','！');
        if(Regex.IsMatch(plain,@"^(?:别|不用|不要|请勿|先别|禁止|如何|怎么|教我|假如|如果)"))return null;
        if((LaunchIntent(text)??LaunchIntent(plain)) is WorkRequest start)return start;
        var follow=Regex.Match(plain,@"^(打开|读取|查看|看看)(?:搜索结果的?)?第\s*(\d+|[一二三四五六七])\s*(?:条|个)(?:链接|网页|结果|搜索结果)$");
        if(follow.Success){
            string n=follow.Groups[2].Value;
            int chinese="一二三四五六七".IndexOf(n,StringComparison.Ordinal);
            return new(follow.Groups[1].Value=="打开"?"浏览":"网页",chinese<0?n:(chinese+1).ToString());
        }
        plain=Regex.Replace(plain,@"^(?:在网上|上网|联网)(?:搜索一下|搜索|搜一下|搜|查一下|查找|查询|查)","联网搜索");
        if(Regex.IsMatch(plain,@"^(?:在|用|打开|启动|操作|控制|切换到).{0,48}(?:点击|双击|右击|输入|滚动|拖动|按下|打字|键入|敲入|按键|选中|粘贴|填入|写下|写上)")&&
           !Regex.IsMatch(plain,"怎么办|怎么做|会怎样|为什么|是否|有风险|可以吗|的时候|是什么意思|不生效|没反应|没用|怎么|不要|先别|教程|如何"))return new("电脑",plain);
        if(Regex.IsMatch(plain,@"^(?:点击|双击|按键|右击|滚动|输入文字|执行命令|运行命令|执行 PowerShell|运行 PowerShell).*(?:怎么办|怎么做|会怎样|会发生|为什么|是否|有风险|可以吗|的时候|是什么意思|不生效|没反应|没用)"))return null;
        if(Regex.IsMatch(plain,@"然后|接着|并将|并把|再把|并写|并保存|并整理|再帮我")&&
           Regex.IsMatch(plain,@"文件|目录|文档|报告|命令|网页|联网|搜索|知识库|工作区|MCP|插件"))return new("工作",plain);
        var direct=Regex.Match(plain,@"^(执行命令|运行命令|执行 PowerShell|运行 PowerShell|后台浏览器|后台浏览|读取网页|打开网页|联网搜索|上网搜一下|联网查一下|上网搜索|搜一下|查知识库|搜索知识库|查一下知识库|查询知识库|读取文件|总结文件|整理文件|写入文件|搜索文件内容|查看文件夹|查看目录|列出目录|找一下文件|查找文件|找文件|点击|双击|右击|按键|输入文字|滚动|操作电脑|操作软件)[：:\s]*(.+)$",RegexOptions.Singleline);
        if(direct.Success){
            string verb=direct.Groups[1].Value;
            string action=verb switch{
                "运行命令" or "执行命令" or "执行 PowerShell" or "运行 PowerShell"=>"命令","后台浏览" or "后台浏览器"=>"浏览","打开网页" or "读取网页"=>"网页",
                "联网搜索" or "上网搜一下" or "联网查一下" or "上网搜索" or "搜一下"=>"联网",
                "查知识库" or "搜索知识库" or "查一下知识库" or "查询知识库"=>"知识库","搜索文件内容"=>"搜索","读取文件"=>"读取","写入文件"=>"写入",
                "总结文件" or "整理文件"=>"整理","找文件" or "找一下文件" or "查找文件"=>"找文件","查看目录" or "查看文件夹" or "列出目录"=>"目录",
                "输入文字"=>"输入","操作电脑" or "操作软件"=>"电脑",_=>verb
            };
            string value=direct.Groups[2].Value.Trim();
            if(action=="目录"&&LocalPath(value) is {Length:>0} folder)value=folder;
            if(action=="写入"&&!value.Contains('|')&&!value.Contains('｜'))return new("工作",plain);
            return new(action,value);
        }
        string path=LocalPath(plain);
        if(path!=""){
            if(Regex.IsMatch(plain,"保存到|写入|新建|创建|删除|移动到|替换|然后|再帮我|并把"))return new("工作",plain);
            if(Regex.IsMatch(plain,"文件夹|目录|有什么|有哪些|有啥|看一下|看下|看看|查看|列出|找一下|查找|读一下|读取|总结|整理|搜索|有多少")){
                var pattern=Regex.Match(plain,@"\*\.[a-zA-Z0-9]{1,12}\b");
                if(pattern.Success)return new("找文件",path+" | "+pattern.Value);
                if(Regex.IsMatch(plain,"总结|整理|概括"))return new("整理",path);
                if(Regex.IsMatch(plain,"读取|读一下")||Path.HasExtension(path)&&!Regex.IsMatch(plain,"文件夹|目录|有什么|有哪些"))return new("读取",path);
                return new("目录",path);
            }
        }
        if(Regex.IsMatch(plain,@"^(?:看一下|看下|看看|列出|查看)?(?:当前|这个)?(?:工作区|目录|文件夹)(?:里|下|中|中都)?(?:有啥|有什么|有哪些|有多少)?(?:文件|内容|东西)?$"))return new("目录","");
        if(Regex.IsMatch(plain,@"^(?:看看|查看|列出|查一下)?(?:我|我的)?(?:今天|今日)?(?:有|还有)?(?:哪些|什么)?(?:待办|待办事项|待办任务)(?:清单|列表|吗|呢)?$|^今天还有什么要做的?$"))return new("今日","");
        var task=Regex.Match(plain,@"^(?:(?:新增|添加|新建|记下|加|记)(?:一?[条个项])?待办(?:事项)?[，,：:\s]*|待办[：:])(.+)$");
        if(task.Success)return new("待办",task.Groups[1].Value);
        var done=Regex.Match(plain,@"^(完成|恢复|删除)待办\s*#?(\d+)(?:号)?$");
        if(done.Success)return new(done.Groups[1].Value=="删除"?"删除待办":done.Groups[1].Value,done.Groups[2].Value);
        if(Regex.IsMatch(plain,@"^(?:在)?(?:提醒我|设个提醒|设一个提醒|(?:每|今天|明|后天|早上|今晚|周|工作日|上午|中午|下午|晚上|傍晚|[0-9零一二两三四五六七八九十半]).{0,21}?(?:提醒我|叫我|通知我))"))return new("提醒",plain);
        var goal=Regex.Match(plain,@"^(?:拆解任务|制定计划|拆一下任务)[：:\s]*(.+)$");
        if(goal.Success)return new("计划",goal.Groups[1].Value);
        if(Regex.IsMatch(plain,"^操作当前窗口"))return new("电脑",plain);
        if(Regex.IsMatch(plain,@"^(?:列出|看看|查看)(?:当前|打开的|所有)?窗口"))return new("窗口","");
        if(Regex.IsMatch(plain,@"^(?:搜索|查询|联网|上网|找一下|查一下|整理|阅读|生成报告|写一份|新建文件|创建文件|写文件|调用插件|调用MCP|从知识库|在工作区|给文件|读取|总结一下)|https?://|知识库.{0,15}(?:找|搜|查)"))return new("工作",plain);
        return null;
    }
    internal static WorkRequest Proposal(string json){
        try{
            json=json.Trim();
            int cut=json.IndexOf('\n');
            if(json.StartsWith("```")&&json.EndsWith("```")&&cut>0&&cut<json.Length-3)json=json[(cut+1)..^3].Trim();
            var item=JsonSerializer.Deserialize<WorkRequest>(json,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(item!=null&&(Commands.Contains(item.Verb)||item.Verb=="答复")&&item.Verb is not ("工作" or "工作台" or "电脑" or "删除待办" or "恢复" or "替换" or "计划")&&
               item.Arg!=null&&item.Arg.Length<=3500&&!item.Arg.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t')))return item;
        }catch(JsonException){}
        throw new InvalidOperationException("模型未给出有效工具步骤，已停止。可从工作台选择具体操作。");
    }
}
