namespace Aemeath;

// Only explicit user input reaches Parse. Observations and model output use the restricted step decoder.
internal sealed record WorkRequest(string Verb,string Arg) {
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int Offset {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int Limit {get;init;}
    internal bool IsFileRead=>Verb is "读取" or "目录" or "找文件" or "搜索";
    internal bool ValidPage=>Offset is >=0 and <=12000000 && Limit is >=0 and <=200 && (Verb=="读取"||Offset+Limit==0);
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
    // Keep path components (including spaces and names such as “目录”) intact.
    // An unquoted suffix can only end the path after the last directory separator.
    static readonly Regex PathToken=new(@"[""“「](?<p>[A-Za-z]:[\\/][^""”」\r\n]*)[""”」]|(?<p>[A-Za-z]:[\\/][^""“”「」\r\n]*?)(?=[^\\/\r\n]*$)(?=(?:\s+(?:这个)?(?:文件夹|目录|路径)|\s*(?:这个|的)(?:文件夹|目录|路径|内容|正文)|\s*(?:(?:文件夹|目录|路径)(?:下|内|中|里)|(?:\s+|(?:下|里|内|中|之后|后)\s*)(?:然后|再|并|接着|之后|后)?(?:帮我|给我|请|写个|写一|做个|编写|开发|生成|新建|创建|编译|打包)|(?:文件夹|目录)?(?:里面|里的|里有|中有|下有|下都|下的|有哪些|有什么|有啥)|，|,|[?？。！]|$)))",RegexOptions.IgnoreCase);
    internal static string LocalPath(string input)=>PathToken.Match(input).Groups["p"].Value.Trim();
    // Match the action outside the path. A folder can itself be named "打包工具".
    internal static bool FileTask(string text){
        string task=PathToken.Replace(text," ");
        if(Regex.IsMatch(task,@"(?:仅|只)(?:想|需|需要)?(?:看|查|分析|解释|列|读)|(?:别|不要|禁止|不用|无需|请勿).{0,8}(?:写|做|创建|生成|修改|开发|编译|打包|执行)|如何|怎么(?:在|用|做|写|生成|编译|打包)"))return false;
        if(Regex.IsMatch(task,@"(?:有哪些|有没有|是否有|找一下|查找|搜索).{0,20}(?:写好|生成|创建|编译|打包|开发|制作)(?:好|过|出|的|了)|(?:开发|编译|打包)工具.{0,6}(?:有哪些|有什么|有几个)"))return false;
        return Regex.IsMatch(task,@"(?:写|做|建|编)(?:一?[个份段套款张版]|出一|成一)|"+
            @"(?:编写|创建|新建|实现|开发|制作|生成|构建|编译|打包|导出|保存)(?!时间|日期|人|者|好的|过的|的|结果|记录|日志|环境|器|失败|错误|说明|方式|步骤|教程)"+
            @"(?:一下|为|成|到|一?[个份段套款张版]|.{0,30}(?:程序|工具|应用|项目|文件|代码|脚本|文档|报告|可执行|exe))|"+
            @"(?:帮我|给我|请|下|里|中|内)\s*(?:写|做|建)(?:程序|工具|脚本|代码|文件|软件|应用)|(?:帮我|给我|请|并|再|下|内)\s*(?:编译|打包)(?:一下|这个项目)?[。！! ]*$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    internal static bool Explicit(string msg)=>msg.TrimStart().StartsWith('/')||msg.TrimStart().StartsWith('／');
    static readonly Regex StartVerb=new(@"^(?:(?:麻烦|麻烦你|小星|请|请你|能不能|你能不能|能否|你能否|你可不可以|可不可以|你可以|你能|可以|能|帮我|帮忙|给我|替我|为我|一下|现在|我想让你|我想|你好|你|再)[，,\s]*)*(?:(?:打开|启动|运行|开一下|开下|开启|拉起)(?:一下|下)?\s*(?<subject>.+)|把(?<subject>.+?)(?:给我)?(?:打开|启动|运行)(?:一下|下)?)$",RegexOptions.IgnoreCase|RegexOptions.NonBacktracking);
    internal static WorkRequest LaunchIntent(string text){
        text=Regex.Replace(text.Trim(),@"[？?。！!\s]+$","").Trim();
        text=Regex.Replace(text,@"^(?:(?:你好|小星|麻烦你|请你)[，,]\s*)+","");
        text=Regex.Replace(text,@"(?:[，,]\s*)?(?:可以吗|好不好|行不行|好吗|行吗|吗|(?<!什)么|呗|吧|呀|啊|嘛|呢)$","").TrimEnd();
        text=Regex.Replace(text,@"^(?:请|帮我)?只(?:需要|用|要)?(?=(?:打开|启动|运行))","");
        text=Regex.Replace(text,@"(?:[，,]\s*(?:不操作|(?:不要|不用|不需要|无需|别再|别)(?:再|进行|在里面|在里边|在其中|在软件里)*(?:操作|点按|点击|截图|截屏|看屏|查看|输入|控制)(?:鼠键|鼠标|键盘|软件|它|了)?|只打开)|[，, ]*(?:就好|即可|就行))$","").TrimEnd();
        if(Regex.IsMatch(text,@"(?:有什么|有风险|会卡|安全$|会发生|会怎样|只是|比如|例子|没用|不起作用|什么意思|心扉|心结|心房|的大门|模式$|能做什么|^(?:打开|启动)了)"))return null;
        if(text.Length>180||Regex.IsMatch(text,@"(?:不要|不用|别再|别帮|暂不|先别|(?<!能)不能|不准|不想|无法|失败|不了|没反应|要多久|多久|多长时间|能玩吗|需要多久|是不是|为什么|的原因|卡住|闪退|崩溃|报错|错误|黑屏|出错|怎么|如何|教程|权限|是什么|会不会|是否|需要|提示|慢了|之后|然后|接着|并且|并将|顺便|再帮|而不|例如|假如|如果|命令|脚本|网页|网址|链接|文件夹|目录|搜索结果|点击|双击|按键|输入|打字|键入|敲入|填入|写下|写上|粘贴|滚动|拖动|按下|选中|登录|更新|安装|下载|[，,；;。\r\n])"))return null;
        var m=StartVerb.Match(text);
        if(!m.Success)return null;
        string name=m.Groups["subject"].Value.Trim();
        if(Regex.IsMatch(name,@"^(?:下|游戏|程序|软件|应用|工作台|助手模式|陪伴模式|麦克风|语音|语音回复|语音朗读|朗读|自动朗读|看屏|看屏幕|自动看屏|按需看屏|记忆|思考|悬浮球|设置|电脑|工具|网络|窗口|电脑上的游戏|电脑上的软件|一下)$"))return null;
        name=Regex.Replace(name,@"^(?:我?的?(?:这台)?电脑上(?:的)?|本机(?:上)?(?:的)?|桌面上(?:的)?)","").Trim();
        bool explicitApp=Regex.IsMatch(name,@"^(?:应用|软件|程序)");
        bool game=!explicitApp&&(name.StartsWith("游戏")||name.EndsWith("游戏"));
        bool suffix=game&&!name.StartsWith("游戏");
        name=Regex.Replace(name,@"^(?:游戏|应用程序|应用|软件|程序)(?:中的|里的|：|:)?\s*","").Trim();
        name=Regex.Replace(name,suffix?@"(?:这款游戏|这个游戏|游戏)$":@"(?:这个软件|这个应用|这款软件)$","").Trim();
        bool launcher=name.EndsWith("启动器");
        if(launcher)name=Regex.Replace(name,@"的?启动器$","").Trim();
        name=name.Trim('《','》','「','」','“','”','"',' ','【','】','\'');
        if(!AppCatalog.SafeName(name)||Regex.IsMatch(name,@"(?:\.(txt|pdf|docx?|xlsx?|md|json|png|lnk|bat|ps1|cmd)|时|后|的时候|没|不|了吗|呢)$|^(?:第|这个|那个|一[个下]|自动|指定|所有|运行|命令行|PowerShell\b|cmd\b)",RegexOptions.IgnoreCase))return null;
        return new(game&&!launcher?"启动游戏":"打开应用",game?name:AppCatalog.BrowserName(name)??name);
    }
    internal bool WindowView=>Verb is "打开并查看" or "看窗口";
    // Only a user's own explicit, named visual request can expose a capture tool.
    // Reading text from the window cannot widen this to clicks or additional captures.
    internal static WorkRequest WindowRequest(string text){
        if(string.IsNullOrWhiteSpace(text)||text.Length>320||ScreenTool.Blocked(text))return null;
        text=Regex.Replace(text,@"[，,]\s*(?:仅查看|只看不操作|不操作|不用操作|不要操作|无需操作|不要动鼠键|不用点击)[。！!？? ]*$","");
        if(Regex.IsMatch(text,@"不要|不用|别看|禁止|先别|无需|点击|按下|按键|输入|键入|粘贴|滚动|拖动|发送|切换标签|登录|密码|支付|验证码|口令|密钥|私钥|银行卡"))return null;
        string plain=text.Trim().TrimEnd('？','?','。','!','！','吗','呢');
        if(Regex.IsMatch(plain,@"[A-Za-z]:[\\/]|工作区|文件夹|目录|项目|文件名|文档正文|有哪些文件|有什么文件|知识库"))return null;
        const string what=@"(?:界面|页面|网页|标签页|网站|画面|窗口标题|标题|屏幕|窗口内容|窗口)";
        const string view=@"(?:截图|截屏|查看|看看|看一下|看下|看一看|识别|告诉我|检查|确认一下|描述|说说)";
        plain=Regex.Replace(plain,@"(?<=[\p{L}\p{N}])(?<![并后再且便我你请])(?=(?:看看|看一下|看下|查看|截屏|截图)(?:现在|当前|目前|什么|显示|窗口|界面|页面))","，");
        var split=Regex.Match(plain,@"^(?<open>.{1,160}?)(?:\s*[，,。；;]\s*|\s+|然后|之后|并且|并|再|后)(?<look>(?:然后|再|顺便|帮我|请|你|并|之后|后|\s)*"+view+@".{0,72})$",RegexOptions.NonBacktracking);
        if(split.Success){
            string tail=split.Groups["look"].Value;
            if(Regex.IsMatch(tail,@"(?:^|然后|再|顺便|帮我|请|并|你|之后|后)"+view)&&
               Regex.IsMatch(tail,what+@"|截图|截屏|现在.*(?:哪里|什么|哪儿)|显示.*什么|有什么|打开了什么")&&
               LaunchIntent(split.Groups["open"].Value.Trim()) is {Verb:"打开应用"} start)
                return new("打开并查看",start.Arg);
        }
        var explicitShot=Regex.Match(plain,@"^(?:(?:请|帮我|给我|麻烦你)\s*)*(?:截图|截屏|截一下)(?:看看|查看|看下|看一下)?\s*(?<target>[^，,。；;]{1,62}?)(?:的?窗口|的?界面|的?画面|的?页面)?$");
        if(explicitShot.Success){
            string label=explicitShot.Groups["target"].Value.Trim();
            if(AppCatalog.SafeName(label)&&!Regex.IsMatch(label,"什么|怎么|显示|现在|当前|正在|屏幕|桌面|单个|整个|所有|前台|^(?:我|这个|那个|你|给我看)$"))
                return new("看窗口",AppCatalog.BrowserName(label)??label);
        }
        var existing=Regex.Match(plain,@"^(?:帮我|请|请你|麻烦你|能不能|你能)*"+view+@"(?:一下|看看|下|看一下)?\s*(?<app>[^，,。；;]{1,64}?)(?:[，, ]*现在|当前|目前|上面|正在|显示|停留|是什么|什么|里有什么|有什么|的?"+what+@").{0,42}$");
        if(existing.Success&&Regex.IsMatch(plain,what+@"|显示.*什么|有什么|打开了什么")){
            string name=existing.Groups["app"].Value.Trim().TrimEnd('的');
            if(!Regex.IsMatch(plain,what)&&AppCatalog.BrowserName(name)==null&&!plain.Contains("截图")&&!plain.Contains("截屏"))return null;
            if(name.EndsWith("打开")||!AppCatalog.SafeName(name)||name is "我的" or "这" or "我" or "电脑" or "屏幕")return null;
            return new("看窗口",AppCatalog.BrowserName(name)??name);
        }
        return null;
    }
    // A compound request must keep its launch target separate from the text to type.
    internal static WorkRequest LaunchPrefix(string text){
        if(text.Length>4096)return null;
        foreach(Match cut in Regex.Matches(text,@"[，,]|然后|再帮我|接着|并且|(?:并|再|之后|后)(?=(?:帮我|在|输入|点击|写下|打字|键入|填入|选中|粘贴|按下))")){
            if(cut.Index>180)break;
            if(LaunchIntent(text[..cut.Index]) is { } goal)return goal;
        }
        return null;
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
        var link=Regex.Match(plain,@"^(?:打开|查看|访问|阅读)(?:一下)?(?:网页|网站|链接|网址)?[：:\s]*(https?://[^\s]+)$",RegexOptions.IgnoreCase);
        if(link.Success)return new("网页",link.Groups[1].Value);
        if(WindowRequest(text) is { } view)return view;
        if((LaunchIntent(text)??LaunchIntent(plain)) is WorkRequest start)return start;
        var follow=Regex.Match(plain,@"^(打开|读取|查看|看看)(?:搜索结果的?)?第\s*(\d+|[一二三四五六七])\s*(?:条|个)(?:链接|网页|结果|搜索结果)$");
        if(follow.Success){
            string n=follow.Groups[2].Value;
            int chinese="一二三四五六七".IndexOf(n,StringComparison.Ordinal);
            return new(follow.Groups[1].Value=="打开"?"浏览":"网页",chinese<0?n:(chinese+1).ToString());
        }
        plain=Regex.Replace(plain,@"^(?:在网上|上网|联网)(?:搜索一下|搜索|搜一下|搜|查一下|查找|查询|查)","联网搜索");
        if(LocalPath(plain)!=""&&FileTask(plain)&&!Regex.IsMatch(plain,@"^(执行命令|运行命令|执行 PowerShell|运行 PowerShell|写入文件)"))
            return new("工作",plain);
        if(Regex.IsMatch(plain,@"^(?:在|用|打开|启动|运行|开启|操作|控制|切换到).{0,48}(?:点击|双击|右击|输入|滚动|拖动|按下|打字|键入|敲入|按键|选中|粘贴|填入|写下|写上)")&&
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
            if(action is "目录" or "读取"&&LocalPath(value) is {Length:>0} local)value=local;
            if(action=="写入"&&!value.Contains('|')&&!value.Contains('｜'))return new("工作",plain);
            return new(action,value);
        }
        string path=LocalPath(plain);
        if(path!=""){
            string intentText=plain.Replace(path,"",StringComparison.Ordinal);
            if(Regex.IsMatch(intentText,"保存到|写入|新建|创建|删除|移动到|替换|然后|再帮我|并把"))return new("工作",plain);
            if(Regex.IsMatch(intentText,"文件夹|目录|有什么|有哪些|有啥|看一下|看下|看看|查看|列出|找一下|查找|读一下|读取|总结|整理|搜索|有多少")){
                var pattern=Regex.Match(plain,@"\*\.[a-zA-Z0-9]{1,12}\b");
                if(pattern.Success)return new("找文件",path+" | "+pattern.Value);
                if(Regex.IsMatch(intentText,"总结|整理|概括"))return new("整理",path);
                if(Regex.IsMatch(intentText,"读取|读一下")||Path.HasExtension(path)&&!Regex.IsMatch(intentText,"文件夹|目录|有什么|有哪些|有啥|里面(?:都有|有|的文件)|里[有的]|下有|下的|有多少"))return new("读取",path);
                return new("目录",path);
            }
        }
        if(Regex.IsMatch(plain,@"^(?:看一下|看下|看看|列出|查看)?(?:当前|这个)?(?:工作区|目录|文件夹)(?:里|下|中|中都)?(?:有啥|有什么|有哪些|有多少)?(?:文件|内容|东西)?$"))return new("目录","");
        if(Regex.IsMatch(plain,@"^(?:看看|查看|列出|查一下)?(?:我|我的)?(?:今天|今日)?(?:有|还有)?(?:哪些|什么)?(?:待办|待办事项|待办任务)(?:清单|列表|吗|呢)?$|^今天还有什么要做的?$"))return new("今日","");
        var task=Regex.Match(plain,@"^(?:(?:新增|添加|新建|记下|加|记)(?:一?[条个项])?待办(?:事项)?[，,：:\s]*|待办[：:])(.+)$");
        if(task.Success)return new("待办",task.Groups[1].Value);
        var done=Regex.Match(plain,@"^(完成|恢复|删除)待办\s*#?(\d+)(?:号)?$");
        if(done.Success)return new(done.Groups[1].Value=="删除"?"删除待办":done.Groups[1].Value,done.Groups[2].Value);
        if(Regex.IsMatch(plain,@"^(?:在)?(?:提醒我|设个提醒|设一个提醒|(?:每|今天|明|后天|早上|今晚|周|下周|下星期|星期|工作日|上午|中午|下午|晚上|傍晚|[0-9零一二两三四五六七八九十半]).{0,21}?(?:提醒我|叫我|通知我))"))return new("提醒",plain);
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
            if(item!=null&&!item.ValidPage)throw new InvalidOperationException("读取页码超出范围。");
            if(item?.Verb=="写入"&&item.Arg!=null&&!item.Arg.Contains('|')&&!item.Arg.Contains('｜')){
                using var data=JsonDocument.Parse(json);
                foreach(var property in data.RootElement.EnumerateObject())
                    if(property.Name.Equals("Content",StringComparison.OrdinalIgnoreCase)&&property.Value.ValueKind==JsonValueKind.String){
                        item=item with {Arg=item.Arg+" | "+property.Value.GetString()};break;
                    }
            }
            if(item!=null&&(Commands.Contains(item.Verb)||item.WindowView||item.Verb=="答复")&&item.Verb is not ("工作" or "工作台" or "电脑" or "删除待办" or "恢复" or "计划")&&
               item.Arg!=null&&item.Arg.Length<=(item.Verb=="答复"?16000:item.Verb is "写入" or "替换"?10000:3500)&&!item.Arg.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t')))return item;
        }catch(JsonException){}
        throw new InvalidOperationException("模型未给出有效工具步骤，已停止。可从工作台选择具体操作。");
    }
}
