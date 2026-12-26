using System.Net;
using System.Net.Http;
namespace Aemeath;
internal partial class ChatWindow {
    // An isolated transport for --sync-test. No credentials or traffic leave the test process.
    sealed class ApiFixture:HttpMessageHandler {
        internal int Requests;
        internal int PauseAt;
        internal TaskCompletionSource Paused=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal string Body="";
        internal Queue<string> Steps=new();
        internal Queue<(string name,string arguments)> Calls=new();
        internal Queue<(string name,string arguments)[]> Batches=new();
        internal bool RejectTools,RejectThinking;
        internal string Plan="";
        internal bool Auth;
        internal HttpStatusCode Status=HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            token.ThrowIfCancellationRequested();Requests++;
            Auth=request.Headers.Authorization?.Parameter=="fixture-only";
            Body=await request.Content.ReadAsStringAsync(token);
            if(Requests==PauseAt){
                Paused.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(10),token);
                throw new TimeoutException("fixture did not receive stop");
            }
            using var data=JsonDocument.Parse(Body);
            var root=data.RootElement;
            if(request.RequestUri.AbsoluteUri!="https://chat.example.invalid/v1/chat/completions"||
               root.GetProperty("model").GetString() is not ("test-model" or "qwen-test")||request.Method!=HttpMethod.Post)
                throw new Exception("wrong endpoint or model");
            if(RejectThinking&&root.TryGetProperty("chat_template_kwargs",out _))
                return new HttpResponseMessage(HttpStatusCode.BadRequest){Content=new StringContent("unknown field: chat_template_kwargs")};
            if(root.TryGetProperty("tools",out var tools)){
                Plan=Body;
                if(RejectTools)return new HttpResponseMessage(HttpStatusCode.BadRequest);
                if(Batches.TryDequeue(out var batch)){
                    object[] Group(bool full,bool rest=false)=>batch.Select((c,k)=>(object)new{
                        index=k,id=rest?null:"batch_"+Requests+"_"+k,type="function",
                        function=new{name=rest?null:c.name,arguments=full?c.arguments:rest?c.arguments[3..]:c.arguments[..3]}
                    }).ToArray();
                    string Frame(object[] data)=>"data: "+JsonSerializer.Serialize(new{choices=new[]{new{delta=new{tool_calls=data}}}})+"\n\n";
                    string value=root.GetProperty("stream").GetBoolean()?
                        Frame(Group(false))+Frame(Group(false,true).Reverse().ToArray())+"data: [DONE]\n\n":
                        JsonSerializer.Serialize(new{choices=new[]{new{message=new{tool_calls=Group(true)},finish_reason="tool_calls"}}});
                    return new HttpResponseMessage(Status){Content=new StringContent(value)};
                }
                if(Calls.TryDequeue(out var call)){
                    if(!tools.EnumerateArray().Any(t=>t.GetProperty("function").GetProperty("name").GetString()==call.name))
                        throw new Exception("tool schema missing");
                    string callId=root.GetProperty("tool_choice").GetString()=="auto"?"turn_"+Requests:"call_081";
                    object Tool(string name,string args,string id)=>new{index=0,id,type="function",function=new{name,arguments=args}};
                    string Chunk(object x)=>"data: "+JsonSerializer.Serialize(new{choices=new[]{new{delta=new{tool_calls=new[]{x}}}}})+"\n\n";
                    var response=root.GetProperty("stream").GetBoolean()?
                        Chunk(Tool(call.name,call.arguments[..3],callId))+Chunk(Tool(null,call.arguments[3..],null))+"data: [DONE]\n\n":
                        JsonSerializer.Serialize(new{choices=new[]{new{message=new{tool_calls=new[]{Tool(call.name,call.arguments,callId)}},finish_reason="tool_calls"}}});
                    return new HttpResponseMessage(Status){Content=new StringContent(response)};
                }
            }
            if(root.GetProperty("messages").EnumerateArray().Any(m=>m.GetProperty("role").GetString()=="tool")){
                var messages=root.GetProperty("messages");
                if(root.TryGetProperty("tool_choice",out var choice)&&choice.GetString()=="auto"){
                    for(int j=2;j<messages.GetArrayLength();){
                        foreach(var item in messages[j++].GetProperty("tool_calls").EnumerateArray())
                            if(item.GetProperty("id").GetString()!=messages[j++].GetProperty("tool_call_id").GetString())
                                throw new Exception("mismatched assistant return");
                    }
                }else if(messages.GetArrayLength()!=4||messages[3].GetProperty("tool_call_id").GetString()!="call_081"||
                   messages[2].GetProperty("tool_calls")[0].GetProperty("id").GetString()!="call_081")throw new Exception("mismatched function return");
            }
            var parts=new[]{"<thi","nk>internal</think>[","<轻声",">","]好呀，","我们走吧。"};
            if(Steps.Count>0)parts=new[]{Steps.Dequeue()};
            string text=root.GetProperty("stream").GetBoolean()?
                string.Concat(parts.Select(p=>"data: "+JsonSerializer.Serialize(new{choices=new[]{new{delta=new{content=p}}}})+"\n\n"))+"data: [DONE]\n\n":
                JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=parts.Length==1?parts[0]:"完整回复"}}}});
            return new HttpResponseMessage(Status){Content=new StringContent(text)};
        }
    }
    async Task VerifyApi(Action<bool,string> check){
        if(!preview||Paths.Data==Paths.Root)throw new InvalidOperationException();
        const string url="https://chat.example.invalid/v1";
        var fake=new ApiFixture();
        using var test=new HttpClient(fake);
        apiTestTransport=test;
        try{
            SettingsClick(null,null);
            Provider.SelectedIndex=1;
            ApiAddress.Text=url;ApiModel.Text="test-model";ApiSecret.Password="fixture-only";
            ApiHistory.IsChecked=ApiImages.IsChecked=UseSpeech.IsChecked=false;
            ApiStream.IsChecked=true;Preload.IsChecked=false;
            TestApiClick(null,null);
            for(int i=0;apiProbe!=null&&i<150;i++)await Task.Delay(20);
            check(ApiResult.Text.StartsWith("收到回复")&&fake.Auth&&fake.Requests==1,"API settings connection test");
            using(var data=JsonDocument.Parse(fake.Body))
                check(data.RootElement.GetProperty("messages").GetArrayLength()==1,"probe excludes role and history");
            ApplyClick(null,null);
            check(UsingApi&&!engine.Loaded&&!ScreenEnabled&&!Think.IsEnabled,"API mode stops local engine and auto-screen");
            var saved=Options.Load().Api;
            check(saved.HasKey&&!File.ReadAllText(Options.FileName).Contains("fixture-only")&&ApiSecret.Password.Length==0,"no plaintext key in saved settings");
            int count=db.Recent().Count;
            await Talk("打个招呼。",null,false);
            check(db.Recent().Count==count+1&&db.Recent().Last().Reply=="[<轻声>]好呀，我们走吧。"&&fake.Auth,
                "streamed API response keeps speech cues and excludes reasoning");
            using(var data=JsonDocument.Parse(fake.Body)){
                var messages=data.RootElement.GetProperty("messages");
                check(messages.GetArrayLength()==2&&messages[0].GetProperty("content").GetString().Contains("[<动作或语气>]"),
                    "API cue instruction without local history");
            }
            bool rejected=false;
            try{saved.Create("https://other.example.invalid/v1","test-model","",false,true,false,false);}
            catch(InvalidOperationException){rejected=true;}
            check(rejected,"changed endpoint requires new or cleared key");
            rejected=false;
            try{ApiOptions.Endpoint("http://outside.example.invalid/v1");}catch(InvalidOperationException){rejected=true;}
            check(rejected&&ApiOptions.Endpoint("http://127.0.0.1:1234").AbsolutePath=="/v1/chat/completions","API address validation");
            var plain=saved.Create(saved.Address,saved.Model,"",true,false,false,false);
            var prompt=new List<Line>{new("user","测试")};
            check(await ModelApi.Send(plain,prompt,null,life.Token,test)=="完整回复"&&!fake.Auth,"non-streaming JSON and cleared key");
            int requests=fake.Requests;
            rejected=false;
            try{await ModelApi.Send(plain,new(){new("user",new object[]{})},null,life.Token,test);}
            catch(InvalidOperationException){rejected=true;}
            check(rejected&&fake.Requests==requests,"image opt-in required");
            plain.AllowImage=true;
            var photo=db.Build(card,opt,"画面测试",new byte[]{1,2,3},false,out _);
            await ModelApi.Send(plain,photo,null,life.Token,test);
            check(fake.Body.Contains("image_url")&&fake.Body.Contains("data:image/jpeg;base64,AQID"),"manual image request format");
            opt.Api.ShareHistory=true;
            var withContext=db.Build(card,opt,"下一句",null,false,out _);
            check(withContext.Count>2&&withContext.Any(m=>m.content as string=="打个招呼。"),"explicit history opt-in");
            check(!withContext.Any(m=>m.content is string t&&t.Contains("work-fixture")),"API history omits work messages");
            await VerifyWorkApi(check,fake);
            opt.Api.ShareHistory=false;
            fake.Status=HttpStatusCode.Unauthorized;
            rejected=false;
            try{await ModelApi.Send(saved,prompt,null,life.Token,test);}
            catch(InvalidOperationException e){rejected=e.Message.Contains("401")&&!e.Message.Contains("fixture-only");}
            check(rejected&&fake.Auth,"saved key reload and redacted API failure");
            if(Engine.Available(engine.Size,engine.Device)){
                SettingsClick(null,null);Provider.SelectedIndex=0;ApplyClick(null,null);
                check(!UsingApi&&Think.IsEnabled,"return to local model");
            }
        }finally{apiTestTransport=null;}
    }
}
