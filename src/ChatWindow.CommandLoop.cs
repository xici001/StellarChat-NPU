namespace Aemeath;

internal partial class ChatWindow {
    // Tool output is untrusted. Only locally defined labels and a numeric exit
    // status enter the recovery prompt. Never splice stderr into instructions.
    sealed record CommandFailure(string Kind,string Description,string Advice){
        internal string Feedback=>JsonSerializer.Serialize(new{
            status="error",category=Kind,reason=Description,suggestion=Advice
        },Paths.Fmt);
        internal static CommandFailure Parse(string result){
            if(result=="工作台 · 工具响应超时，已停止。")return new("timeout","命令超时，执行结果待核实",null);
            var code=Regex.Match(result,@"\A工作台 · 退出码 (-?[0-9]+)(?:\r?\n|$)");
            if(!code.Success)return null;
            CommandFailure Issue(string kind,string summary,string hint=null)=>
                new(kind,summary+"（退出码 "+code.Groups[1].Value+"）",hint);
            bool Has(string pattern)=>Regex.IsMatch(result,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Multiline);
            if(Has(@"permission denied|access (?:is )?denied|not authorized|unauthorized|authentication failed|拒绝访问|权限不足|未授权|身份验证失败"))
                return Issue("denied","访问被拒绝，请核对账号和权限");
            if(Has(@"could not resolve hostname|name or service not known"))return Issue("host","无法解析主机名");
            if(Has(@"timed out|操作超时|连接超时"))return Issue("timeout","命令超时，执行结果待核实");
            if(Has(@"connection refused|连接被拒绝"))return Issue("connection","连接被拒绝");
            if(Has(@"^(?:[^\r\n]*[/\\])?(?:ba|z|da)?sh:.*(?:syntax error|unexpected EOF|unmatched|unterminated quoted)")){
                string detail=Has(@"unexpected token\s*['\x60"" ]*\(")?"，遇到意外的左括号":"，请检查引号和括号";
                return Issue("shell_syntax","Shell 语法错误"+detail,
                    "检查引号、括号和多层命令解释器。去掉仅用于排版的复杂处理，按原目标取得必要资料后直接整理。");
            }
            if(Has(@"ParserError|UnexpectedToken|TerminatorExpectedAtEndOfString|MissingEndParenthesis"))
                return Issue("powershell_syntax","PowerShell 语法错误，请检查引号和括号","核对本机 PowerShell 语法，简化命令并修正引号、管道或括号。");
            if(Has(@"CommandNotFoundException|command not found|not recognized as (?:the name|an internal)|无法将.+识别为"))
                return Issue("missing_command","找不到命令","核实命令名和当前环境已有的工具。不要安装依赖或改变系统配置。");
            if(Has(@"ParameterBinding|NamedParameterNotFound|PositionalParameterNotFound|(?:invalid|unknown|unrecognized|illegal) (?:option|argument)|找不到与参数名称"))
                return Issue("argument","参数不受支持","核对当前工具支持的参数和版本，减少不必要的参数。");
            if(Has(@"ItemNotFoundException|PathNotFound|Cannot find path|No such file or directory|找不到路径"))
                return Issue("missing_path","路径不存在","只在当前授权范围内核实工作目录和文件名，先查证再继续。");
            var compiler=Regex.Match(result,@"(?im)\(([0-9]{1,7}),[0-9]{1,7}\)\s*:\s*(?:error|错误)\s+((?:CS|TS|BC)[0-9]{3,6})\b");
            if(compiler.Success)
                return Issue("compiler","编译错误 "+compiler.Groups[2].Value+"，第 "+compiler.Groups[1].Value+" 行",
                    "先读取相关源码并定位报错。按原任务授权修正后重新构建，检查产物。");
            return Issue("unknown","命令未成功结束，执行结果待核实");
        }
    }

    // One instance per user task. A proposal consumes a planning round even if
    // skipped; only an actual dispatch may change the visible execution record.
    sealed class CommandLoop {
        readonly HashSet<string> seen=new(StringComparer.Ordinal);
        int duplicates,failures;
        bool checkEffects;
        internal string Notice{get;private set;}="";
        internal bool Pending=>Notice!="";
        internal bool Stuck=>duplicates>=3;
        internal string Instructions=>Notice+
            "分析错误摘要与之前的实际结果，在原目标和授权范围内调整下一步，继续完成任务。"+
            "不要仅复述错误，不要重复相同命令、已经完成的步骤或可能已生效的修改。结果不确定时先只读核对。"+
            "不能通过切换目标、提高权限或更换账号解决。已有资料足够时直接答复。无法安全继续则说明具体原因和未完成部分。";
        internal bool Admit(string command){
            if(!seen.Add(command.Trim().ReplaceLineEndings("\n"))){duplicates++;return false;}
            duplicates=0;
            return true;
        }
        // Extra review for potentially repeated side effects. This is in
        // addition to the regular workspace and command authorization checks.
        static bool MayModify(string text)=>Regex.IsMatch(text,
            @"(?i)(?:\b(?:set|add|remove|new|move|copy|rename|clear|start|stop|restart|install|uninstall|update|out|export|invoke)-[a-z]|\b(?:del|erase|rm|mv|cp|ren|mkdir|touch|tee|kill|sudo|runas|push|commit|install|deploy|restart)\b|(?:^|[^-])>)");
        internal bool NeedsCheck(WorkRequest call)=>call.Verb=="命令"&&(checkEffects||Pending&&MayModify(call.Arg));
        internal bool Failed(string command,CommandFailure failure,int step){
            Notice=$"第 {step} 步未完成。{failure.Description}。";
            checkEffects|=MayModify(command);
            return failure.Advice!=null&&++failures<3;
        }
        internal void Completed(WorkRequest call){
            duplicates=0;
            if(call.Verb=="命令"){failures=0;checkEffects=false;}
            Notice="";
        }
    }
}
