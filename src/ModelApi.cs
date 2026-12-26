using System.Net;
using System.Net.Http;

namespace Aemeath;
internal static class ModelApi {
    internal sealed class ThinkingUnsupported:Exception {}
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=Timeout.InfiniteTimeSpan
    };
    static string Failure(HttpStatusCode status)=>(int)status switch{
        401 or 403=>"身份验证失败，请检查密钥和模型访问权限。",
        404=>"请检查接口地址和模型 ID。",
        429=>"请求过多或额度不足，请稍后重试。",
        >=300 and <400=>"接口要求跳转，已停止请求。请直接填写目标地址。",
        400 or 422=>"请核对模型、流式选项及图片支持。",
        _=>"请求失败，请检查服务状态。"
    };
    internal static async Task<string> Send(ApiOptions api,List<Line> messages,Action<string> display,
        CancellationToken cancel,HttpClient transport=null,ModelTools tools=null,bool? thinking=null,int timeoutSeconds=120){
        if(!api.Enabled||string.IsNullOrWhiteSpace(api.Model))throw new InvalidOperationException("请在设置里填写 API 连接信息。");
        if(!api.AllowImage&&messages.Any(m=>m.content is not string))throw new InvalidOperationException("API 的手动图片发送未开启。");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var ct=timeout.Token;
        try{
            object body=tools?.Body(api,messages)??new {model=api.Model,messages,stream=api.Stream};
            var json=JsonSerializer.SerializeToNode(body).AsObject();
            if(thinking.HasValue)
                json["chat_template_kwargs"]=JsonSerializer.SerializeToNode(new{enable_thinking=thinking.Value});
            using var request=new HttpRequestMessage(HttpMethod.Post,ApiOptions.Endpoint(api.Address)){
                Content=new StringContent(json.ToJsonString(),Encoding.UTF8,"application/json")
            };
            api.Authorize(request);
            using var reply=await (transport??Client).SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(thinking.HasValue&&(int)reply.StatusCode is 400 or 422){
                using var error=new StreamReader(await reply.Content.ReadAsStreamAsync(ct));
                var buffer=new char[4096];
                string message=new string(buffer,0,await error.ReadBlockAsync(buffer.AsMemory(),ct));
                if(message.Contains("chat_template_kwargs",StringComparison.OrdinalIgnoreCase)||
                   message.Contains("enable_thinking",StringComparison.OrdinalIgnoreCase))throw new ThinkingUnsupported();
            }
            if(tools?.Planning==true&&(int)reply.StatusCode is 400 or 422)throw new ModelTools.Unsupported();
            if(!reply.IsSuccessStatusCode)throw new InvalidOperationException($"API · HTTP {(int)reply.StatusCode}  "+Failure(reply.StatusCode));
            using var input=new StreamReader(await reply.Content.ReadAsStreamAsync(ct),Encoding.UTF8);
            var raw=new StringBuilder();
            bool ended=false;
            string visible="";
            void Consume(string payload,bool streaming){
                using var data=JsonDocument.Parse(payload);
                var root=data.RootElement;
                if(root.ValueKind!=JsonValueKind.Object||root.TryGetProperty("error",out var error)&&error.ValueKind!=JsonValueKind.Null)
                    throw new InvalidOperationException("API 返回错误，请检查模型和接口设置。");
                if(!root.TryGetProperty("choices",out var choices)||choices.ValueKind!=JsonValueKind.Array||choices.GetArrayLength()==0)return;
                var first=choices[0];
                if(first.ValueKind!=JsonValueKind.Object)return;
                if(first.TryGetProperty("finish_reason",out var finish)&&finish.ValueKind==JsonValueKind.String){
                    if(tools?.Planning==true&&finish.GetString() is not ("tool_calls" or "stop"))throw new InvalidOperationException(ModelTools.Missing);
                    ended=true;
                }
                if(!first.TryGetProperty(streaming?"delta":"message",out var part)||part.ValueKind!=JsonValueKind.Object)return;
                tools?.Accept(part);
                if(tools is {Planning:true,AllowAnswer:false}||!part.TryGetProperty("content",out var chunk)||chunk.ValueKind!=JsonValueKind.String)return;
                raw.Append(chunk.GetString());
                string text=Engine.VisibleAnswer(raw.ToString());
                if(text.Length==0||text==visible)return;
                visible=text;display?.Invoke(text);
            }
            // Some compatible servers always return a single JSON reply.
            string firstLine;
            do{firstLine=await input.ReadLineAsync(ct);}while(firstLine!=null&&string.IsNullOrWhiteSpace(firstLine));
            if(firstLine?.TrimStart().StartsWith('{')==true){
                Consume(firstLine+"\n"+await input.ReadToEndAsync(ct),false);
                ended=true;
            }else{
                for(string line=firstLine;line!=null;line=await input.ReadLineAsync(ct)){
                    if(!line.StartsWith("data:",StringComparison.Ordinal))continue;
                    string payload=line[5..].Trim();
                    if(payload=="[DONE]"){ended=true;break;}
                    if(payload!="")Consume(payload,true);
                }
            }
            ct.ThrowIfCancellationRequested();
            if(ended&&tools?.Planning==true&&(!tools.AllowAnswer||tools.HasCall))return "";
            if(!ended||visible.Length==0)throw new InvalidOperationException("API 没有返回完整正文。请确认支持 Chat Completions，或关闭流式再试。");
            return visible;
        }catch(OperationCanceledException) when(!cancel.IsCancellationRequested){
            throw new InvalidOperationException("API 响应超时，请重试。");
        }catch(Exception ex) when(ex is HttpRequestException or IOException){
            throw new InvalidOperationException("无法连接 API，请检查地址、网络和证书。");
        }catch(JsonException){
            throw new InvalidOperationException("接口返回的数据无法解析，请检查是否兼容 Chat Completions。");
        }
    }
}
