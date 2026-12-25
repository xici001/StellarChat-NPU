using System.Net.Http;
using System.Net.Http.Json;
using WF=System.Windows.Forms;
namespace Aemeath;

internal readonly record struct DisplayScope(string Device,System.Drawing.Rectangle Bounds){
    public static DisplayScope At(nint h){
        var s=WF.Screen.FromHandle(h);
        return new DisplayScope(s.DeviceName,s.Bounds);
    }
    public string Label{
        get{
            var name=Regex.Match(Device,@"\d+$").Value;
            return "显示器 "+name+"（"+Bounds.Width+" × "+Bounds.Height+"）";
        }
    }
}

internal static class ScreenTool {
    public const string Name="look_at_screen";
    // The model never selects a monitor, crop, storage location, executable, or outbound destination.
    public static readonly object[] Tools={
        new{type="function",function=new{name=Name,description="读取对方授权的显示器此刻的一张画面。仅在回答当前请求需要实际看到屏幕时调用。只读，无参数。",
            parameters=new{type="object",properties=new Dictionary<string,object>(),additionalProperties=false}}}
    };
    public const string Rules=@"你负责为桌面聊天助手选择工具。只考虑对方刚刚发来的消息。
需要查看对方电脑此刻的实际画面才能回答时，直接调用 look_at_screen 一次，包括要求你看屏幕、看对方在玩什么、看现在的报错或指出眼前界面应点哪里。只调用工具，不要回答问题。
其他情形只输出 NO，包括普通聊天、关心对方、问你在干嘛、讨论看屏能力、回忆旧画面、让你想象、已明确要求不要看、不需要画面的游戏攻略。模棱两可时选 NO。";
    public static bool Revokes(string text)=>Regex.IsMatch(text,@"(?:停止|关掉|关闭|取消|禁止|不许|不用再|别再|不要再|暂停|撤销).{0,9}(?:看屏|截屏|截图|读屏|看.{0,4}(?:屏幕|桌面|画面)|屏幕授权|屏幕共享|共享屏幕|自动看)|^(?:爱弥斯[，, ]*)?(?:别|不要|请勿)看(?:我|我的)?(?:屏幕|桌面|画面)(?:了|啦)?[。！!~]*$");
    public static bool Blocked(string text)=>Revokes(text)||Regex.IsMatch(text,@"(?i)(?:别|不要|无需|不用|不想|不必|不准|不让|不允许|(?<!能)不能|莫|勿|请勿|免得).{0,10}(?:看|读屏|截图|截屏|识别|获取画面)|别动我的屏幕|不看屏|不要调用|[验校]证码|口令|密码|密钥|助记词|银行卡|支付码|私钥|access.token|api.?key|pass(?:word|code)|\botp\b|do(n't| not).{0,12}(?:look|see|capture|read|screen)|<\|(?:im_start|im_end)|<tool_call|<function=");
    public static bool AllowedForTurn(bool enabled,bool proactive,bool attached,string text)=>
        enabled&&!proactive&&!attached&&!string.IsNullOrWhiteSpace(text)&&!Blocked(text);
    // Accept one validated function call from the engine's structured output only.
    internal static bool IsRequest(JsonElement root){
        if(!root.TryGetProperty("choices",out var list)||list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()!=1)return false;
        var choice=list[0];
        if(!choice.TryGetProperty("finish_reason",out var finish)||finish.GetString()!="tool_calls"||
           !choice.TryGetProperty("message",out var message)||!message.TryGetProperty("tool_calls",out var calls)||
           calls.ValueKind!=JsonValueKind.Array||calls.GetArrayLength()!=1)return false;
        var call=calls[0];
        if(!call.TryGetProperty("type",out var t)||t.GetString()!="function"||
           !call.TryGetProperty("function",out var f)||!f.TryGetProperty("name",out var name)||name.GetString()!=Name||
           !f.TryGetProperty("arguments",out var args))return false;
        if(args.ValueKind==JsonValueKind.Object)return !args.EnumerateObject().Any();
        if(args.ValueKind!=JsonValueKind.String)return false;
        try{using var a=JsonDocument.Parse(args.GetString());return a.RootElement.ValueKind==JsonValueKind.Object&&!a.RootElement.EnumerateObject().Any();}
        catch(JsonException){return false;}
    }
}

internal sealed partial class Engine {
    // The tool selector uses the same local model. No role cards, previous replies or untrusted OCR enter this call.
    internal async Task<bool> WantsScreen(string text,CancellationToken cancel,bool followup=false){
        if(ScreenTool.Blocked(text))return false;
        await Ready(cancel);
        using var requestTimeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(12));
        var ct=requestTimeout.Token;
        var rule=ScreenTool.Rules+(followup?"\n上一轮刚刚查看过当前屏幕。如果对方紧接着问「现在呢」「再看看」「有变化吗」或要求比较当前状态，请调用一次工具重新查看。无关的闲聊仍然只输出 NO。":"");
        var payload=new{
            model=Model,tools=ScreenTool.Tools,tool_choice="auto",think=false,chat_template_kwargs=new{enable_thinking=false},stream=false,temperature=0.03,max_tokens=48,
            messages=new[]{new Line("system",rule),new Line("user",text)}
        };
        try{
            using var response=await client.PostAsJsonAsync(Url("/v1/chat/completions"),payload,ct);
            response.EnsureSuccessStatusCode();
            using var reply=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct),cancellationToken:ct);
            return ScreenTool.IsRequest(reply.RootElement);
        }catch(Exception ex) when(!cancel.IsCancellationRequested && (ex is HttpRequestException or InvalidOperationException or JsonException or OperationCanceledException)){
            Paths.Log("看屏工具未调用 · "+ex.GetType().Name);
            return false;
        }
    }
}
