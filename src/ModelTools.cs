namespace Aemeath;

// Read queries and launches supply their own narrow schema. Validate the call
// against the original request before executing it.
internal sealed record ModelTool(string Name,string Verb,string Parameter,string Description){
    internal static readonly ModelTool[] All={
        new("list_directory","目录","path","列出指定文件夹当前层的文件和子文件夹。工作区根用 .，明确给出的路径须原样使用。"),
        new("read_file","读取","path","读取一个指定文件的正文。整理、报告任务读取来源文件，不能读目标文件。"),
        new("find_files","找文件","query","在工作区按名称或通配符找文件。指定文件夹时格式为 文件夹 | 通配符。"),
        new("search_files","搜索","query","在工作区文件正文中检索关键词。指定目录时传 目录 | 关键词。单行关键词返回文本命中行号，可用 read_file 的 offset 读取附近内容。"),
        new("search_knowledge","知识库","query","检索用户配置的本地知识库。"),
        new("web_search","联网","query","联网搜索关键词。"),
        new("read_webpage","网页","url","读取指定网址或上一页结果编号。"),
        new("browse_page","浏览","target","在后台浏览器打开指定网址、链接编号、内容或返回。")
    };
    internal static ModelTool[] For(string intent)=>intent switch{
        "整理" or "报告"=>All.Where(t=>t.Verb=="读取").ToArray(),
        "目录" or "读取" or "找文件" or "搜索"=>All.Where(t=>t.Verb is "目录" or "读取" or "找文件" or "搜索").ToArray(),
        "网页" or "浏览" or "联网"=>All.Where(t=>t.Verb is "网页" or "浏览" or "联网").ToArray(),
        _=>All.Where(t=>t.Verb==intent).ToArray()
    };
    internal object Describe(bool agent=false){
        var fields=new Dictionary<string,object>{{Parameter,new{type="string",description=Description}}};
        if(Verb=="写入")fields.Add("content",new{type="string",description="写入文件的完整正文，保留换行。"});
        string[] required=fields.Keys.ToArray();
        if(agent&&Verb=="读取"){
            fields.Add("offset",new{type="integer",minimum=1,maximum=12000000,description="文本起始行号，从 1 开始。续读时填写上次末尾的 offset。"});
            fields.Add("limit",new{type="integer",minimum=1,maximum=200,description="最多读取几行，默认 80。文本按字符预算分页。"});
        }
        return new{type="function",function=new{name=Name,description=Description,parameters=new{
            type="object",properties=fields,required,additionalProperties=false}}};
    }
}

// Compatible Chat Completions servers may split a function name or its arguments
// across streamed deltas. Do not expose a partial call to the executor.
internal sealed class ModelTools(ModelTool[] allowed,bool allowAnswer=false){
    internal bool AllowAnswer=>allowAnswer;
    internal bool HasCall{get;private set;}
    internal sealed record Exchange(string Id,string Name,string Arguments,string Result,int Position=0);
    internal sealed record Step(WorkRequest Request,Exchange Call);
    internal List<Exchange> Previous;
    internal sealed class Unsupported:Exception {}
    const int MaxBatch=4;
    sealed class Part {
        internal readonly StringBuilder Id=new(),Name=new(),Arguments=new();
    }
    readonly SortedDictionary<int,Part> parts=new();
    internal string Observation;
    internal bool Planning=>Observation==null;
    internal object Body(ApiOptions api,List<Line> messages){
        if(Planning&&AllowAnswer){
            var turns=new List<object>(messages);
            for(int i=0;i<(Previous?.Count??0);){
                int start=i++;
                while(i<Previous.Count&&Previous[i].Position>0)i++;
                var group=Previous.GetRange(start,i-start);
                turns.Add(new{role="assistant",content=(string)null,tool_calls=group.Select(x=>new{
                    id=x.Id,type="function",function=new{name=x.Name,arguments=x.Arguments}}).ToArray()});
                foreach(var x in group)turns.Add(new{role="tool",tool_call_id=x.Id,content=x.Result});
            }
            return new{model=api.Model,messages=turns,stream=api.Stream,tools=allowed.Select(t=>t.Describe(true)),
                tool_choice="auto",parallel_tool_calls=allowed.All(t=>t.Verb is "目录" or "读取" or "搜索" or "找文件")};
        }
        if(Planning)return new{model=api.Model,messages,stream=api.Stream,tools=allowed.Select(t=>t.Describe()),tool_choice="required"};
        var history=new List<object>(messages);
        var first=parts[0];
        var (id,name,arguments)=(first.Id,first.Name,first.Arguments);
        history.Add(new{role="assistant",content=(string)null,tool_calls=new[]{new{id=id.ToString(),type="function",
            function=new{name=name.ToString(),arguments=arguments.ToString()}}}});
        history.Add(new{role="tool",tool_call_id=id.ToString(),content=Observation});
        return new{model=api.Model,messages=history,stream=api.Stream};
    }
    internal const string Missing="模型未发出有效的只读工具调用，本次没有读取资料。请明确文件或文件夹后重试。";
    static InvalidOperationException Invalid()=>new(Missing);
    internal void Accept(JsonElement part){
        if(!part.TryGetProperty("tool_calls",out var calls)||calls.ValueKind==JsonValueKind.Null)return;
        int cap=allowAnswer?MaxBatch:1;
        if(!Planning||calls.ValueKind!=JsonValueKind.Array||calls.GetArrayLength()>cap)throw Invalid();
        if(calls.GetArrayLength()==0)return;
        HasCall=true;
        var seen=new HashSet<int>();
        for(int i=0;i<calls.GetArrayLength();i++){
            var call=calls[i];
            int n=i;
            if(call.ValueKind!=JsonValueKind.Object||
               call.TryGetProperty("index",out var index)&&(index.ValueKind!=JsonValueKind.Number||!index.TryGetInt32(out n))||
               n<0||n>=cap||!seen.Add(n)||
               call.TryGetProperty("type",out var type)&&type.ValueKind!=JsonValueKind.Null&&(type.ValueKind!=JsonValueKind.String||type.GetString()!="function"))throw Invalid();
            if(!parts.TryGetValue(n,out var p))parts[n]=p=new();
            Append(call,"id",p.Id,240);
            if(!call.TryGetProperty("function",out var f))continue;
            if(f.ValueKind!=JsonValueKind.Object)throw Invalid();
            Append(f,"name",p.Name,80);
            Append(f,"arguments",p.Arguments,12000);
        }
        static void Append(JsonElement obj,string key,StringBuilder buffer,int limit){
            if(!obj.TryGetProperty(key,out var v)||v.ValueKind==JsonValueKind.Null)return;
            if(v.ValueKind!=JsonValueKind.String||buffer.Length+v.GetString().Length>limit)throw Invalid();
            buffer.Append(v.GetString());
        }
    }
    internal WorkRequest Finish(){
        if(parts.Count!=1||!parts.ContainsKey(0))throw Invalid();
        return Decode(parts[0]);
    }
    internal List<Step> FinishBatch(){
        if(!allowAnswer||parts.Count==0)throw Invalid();
        var result=new List<Step>();
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var (i,p) in parts){
            if(i!=result.Count||!ids.Add(p.Id.ToString()))throw Invalid();
            var request=Decode(p);
            // Never execute the safe prefix of a malformed or mixed batch.
            if(parts.Count>1&&!request.IsFileRead)throw Invalid();
            result.Add(new(request,new(p.Id.ToString(),p.Name.ToString(),p.Arguments.ToString(),null,i)));
        }
        return result;
    }
    WorkRequest Decode(Part p){
        var (id,name,arguments)=(p.Id,p.Name,p.Arguments);
        var tool=allowed.FirstOrDefault(t=>t.Name==name.ToString());
        if(tool==null||id.Length==0||id.ToString().Any(char.IsControl))throw Invalid();
        try{
            using var doc=JsonDocument.Parse(arguments.ToString());
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)throw Invalid();
            if(allowAnswer&&tool.Verb=="读取"){
                var keys=new HashSet<string>();
                foreach(var prop in root.EnumerateObject())
                    if(prop.Name is not ("path" or "offset" or "limit")||!keys.Add(prop.Name))throw Invalid();
                if(!root.TryGetProperty("path",out var path)||path.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(path.GetString()))throw Invalid();
                int Number(string key,int max){
                    if(!root.TryGetProperty(key,out var item))return 0;
                    return item.ValueKind==JsonValueKind.Number&&item.TryGetInt32(out int n)&&n>0&&n<=max?n:throw Invalid();
                }
                return new(tool.Verb,path.GetString()){Offset=Number("offset",12000000),Limit=Number("limit",200)};
            }
            if(root.EnumerateObject().Count()!=(tool.Verb=="写入"?2:1)||
               !root.TryGetProperty(tool.Parameter,out var value)||value.ValueKind!=JsonValueKind.String)throw Invalid();
            if(tool.Verb=="写入"){
                var path=value.GetString();
                if(string.IsNullOrWhiteSpace(path)||path.Contains('|')||path.Contains('｜')||
                   !root.TryGetProperty("content",out var body)||body.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(body.GetString()))
                    throw Invalid();
                return new(tool.Verb,path+" | "+body.GetString());
            }
            return new(tool.Verb,value.GetString());
        }catch(JsonException){throw Invalid();}
    }
}
