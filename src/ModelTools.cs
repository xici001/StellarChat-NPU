namespace Aemeath;

// One model-generated, read-only call. A user's path narrows the grant. It never
// substitutes for a missing model argument. A subsequent answer cannot call tools.
internal sealed record ReadTool(string Name,string Verb,string Parameter,string Description){
    internal static readonly ReadTool[] All={
        new("list_directory","目录","path","列出指定文件夹当前层的文件和子文件夹。工作区根用 .，明确给出的路径须原样使用。"),
        new("read_file","读取","path","读取一个指定文件的正文。整理、报告任务读取来源文件，不能读目标文件。"),
        new("find_files","找文件","query","在工作区按名称或通配符找文件。指定文件夹时格式为 文件夹 | 通配符。"),
        new("search_files","搜索","query","在工作区文件正文中检索关键词。"),
        new("search_knowledge","知识库","query","检索用户配置的本地知识库。"),
        new("web_search","联网","query","联网搜索关键词。"),
        new("read_webpage","网页","url","读取指定网址或上一页结果编号。"),
        new("browse_page","浏览","target","在后台浏览器打开指定网址、链接编号、内容或返回。")
    };
    internal static ReadTool[] For(string intent)=>intent switch{
        "整理" or "报告"=>All.Where(t=>t.Verb=="读取").ToArray(),
        "目录" or "读取" or "找文件" or "搜索"=>All.Where(t=>t.Verb is "目录" or "读取" or "找文件" or "搜索").ToArray(),
        "网页" or "浏览" or "联网"=>All.Where(t=>t.Verb is "网页" or "浏览" or "联网").ToArray(),
        _=>All.Where(t=>t.Verb==intent).ToArray()
    };
    internal object Describe()=>new{type="function",function=new{name=Name,description=Description,parameters=new{
        type="object",properties=new Dictionary<string,object>{{Parameter,new{type="string",description=Description}}},
        required=new[]{Parameter},additionalProperties=false}}};
}

// Compatible Chat Completions servers may split a function name or its arguments
// across streamed deltas. Do not expose a partial call to the executor.
internal sealed class ModelTools(ReadTool[] allowed){
    internal sealed class Unsupported:Exception {}
    readonly StringBuilder name=new(),arguments=new(),id=new();
    internal string Observation;
    internal bool Planning=>Observation==null;
    internal object Body(ApiOptions api,List<Line> messages){
        if(Planning)return new{model=api.Model,messages,stream=api.Stream,tools=allowed.Select(t=>t.Describe()),tool_choice="required"};
        var history=new List<object>(messages);
        history.Add(new{role="assistant",content=(string)null,tool_calls=new[]{new{id=id.ToString(),type="function",
            function=new{name=name.ToString(),arguments=arguments.ToString()}}}});
        history.Add(new{role="tool",tool_call_id=id.ToString(),content=Observation});
        return new{model=api.Model,messages=history,stream=api.Stream};
    }
    internal const string Missing="模型未发出有效的只读工具调用，本次没有读取资料。请明确文件或文件夹后重试。";
    static InvalidOperationException Invalid()=>new(Missing);
    internal void Accept(JsonElement part){
        if(!part.TryGetProperty("tool_calls",out var calls)||calls.ValueKind==JsonValueKind.Null)return;
        if(calls.ValueKind!=JsonValueKind.Array||calls.GetArrayLength()>1)throw Invalid();
        if(calls.GetArrayLength()==0)return;
        var call=calls[0];
        if(!Planning||call.ValueKind!=JsonValueKind.Object||
           call.TryGetProperty("index",out var index)&&(index.ValueKind!=JsonValueKind.Number||!index.TryGetInt32(out int n)||n!=0)||
           call.TryGetProperty("type",out var type)&&type.ValueKind!=JsonValueKind.Null&&(type.ValueKind!=JsonValueKind.String||type.GetString()!="function"))throw Invalid();
        static void Append(JsonElement obj,string key,StringBuilder buffer,int limit){
            if(!obj.TryGetProperty(key,out var v)||v.ValueKind==JsonValueKind.Null)return;
            if(v.ValueKind!=JsonValueKind.String||buffer.Length+v.GetString().Length>limit)throw Invalid();
            buffer.Append(v.GetString());
        }
        Append(call,"id",id,240);
        if(!call.TryGetProperty("function",out var f))return;
        if(f.ValueKind!=JsonValueKind.Object)throw Invalid();
        Append(f,"name",name,80);Append(f,"arguments",arguments,12000);
    }
    internal WorkRequest Finish(){
        var tool=allowed.FirstOrDefault(t=>t.Name==name.ToString());
        if(tool==null||id.Length==0||id.ToString().Any(char.IsControl))throw Invalid();
        try{
            using var doc=JsonDocument.Parse(arguments.ToString());
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=1||
               !root.TryGetProperty(tool.Parameter,out var value)||value.ValueKind!=JsonValueKind.String)throw Invalid();
            return new(tool.Verb,value.GetString());
        }catch(JsonException){throw Invalid();}
    }
}
