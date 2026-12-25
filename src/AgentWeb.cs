using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Xml.Linq;
using HtmlAgilityPack;
using Microsoft.Web.WebView2.Core;

namespace Aemeath;
internal static class AgentWeb {
    static readonly HttpClient Client=new(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All,
        ConnectTimeout=TimeSpan.FromSeconds(10),MaxResponseHeadersLength=64,
        ConnectCallback=async(ctx,token)=>{
            var addr=await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host,token);
            var allowed=addr.Where(PublicAddress).ToArray();
            if(allowed.Length==0)throw new InvalidOperationException("仅支持公共网页。");
            var socket=new Socket(SocketType.Stream,ProtocolType.Tcp);
            try{await socket.ConnectAsync(allowed,ctx.DnsEndPoint.Port,token);return new NetworkStream(socket,true);}
            catch{socket.Dispose();throw;}
        },UseProxy=false
    }){Timeout=TimeSpan.FromSeconds(20)};
    internal static bool PublicAddress(IPAddress a){
        if(a.IsIPv4MappedToIPv6)a=a.MapToIPv4();
        if(IPAddress.IsLoopback(a)||a.IsIPv6LinkLocal||a.IsIPv6Multicast||a.IsIPv6SiteLocal||a.Equals(IPAddress.IPv6Any))return false;
        byte[] b=a.GetAddressBytes();
        if(b.Length==16)return (b[0]&0xe0)==0x20;
        return b[0] is not (0 or 10 or 127)&&b[0]<224&&!(b[0]==169&&b[1]==254)&&!(b[0]==172&&b[1]>=16&&b[1]<32)&&
            !(b[0]==192&&b[1]==168)&&!(b[0]==100&&b[1] is >=64 and <=127);
    }
    internal static Uri Address(string input){
        if(!Uri.TryCreate(input.Trim(),UriKind.Absolute,out var uri)||uri.Scheme is not ("https" or "http")||uri.IsLoopback||
           uri.UserInfo!=""||!uri.IsDefaultPort||!uri.Host.Contains('.')&&!uri.Host.Contains(':')||
           IPAddress.TryParse(uri.DnsSafeHost,out var ip)&&!PublicAddress(ip))throw new InvalidOperationException("请输入公开的 HTTP 或 HTTPS 网页地址。");
        return uri;
    }
    static async Task<(string body,Uri url)> Get(string url,CancellationToken cancel){
        using var t=CancellationTokenSource.CreateLinkedTokenSource(cancel);t.CancelAfter(TimeSpan.FromSeconds(24));var ct=t.Token;
        var uri=Address(url);
        for(int i=0;i<5;i++){
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36");
            request.Headers.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.6");
            using var resp=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)resp.StatusCode is >=300 and <400&&resp.Headers.Location is Uri next){uri=Address(new Uri(uri,next).AbsoluteUri);continue;}
            if(!resp.IsSuccessStatusCode)throw new InvalidOperationException($"网页请求返回 HTTP {(int)resp.StatusCode}。");
            var media=resp.Content.Headers.ContentType?.MediaType??"text/html";
            if(!media.StartsWith("text/")&&!media.Contains("xml")&&!media.Contains("json"))throw new InvalidOperationException("只读取文本网页。");
            if(resp.Content.Headers.ContentLength>2500000)throw new InvalidOperationException("页面超过 2.5 MB。");
            await resp.Content.LoadIntoBufferAsync(2500000,ct);
            return(await resp.Content.ReadAsStringAsync(ct),uri);
        }
        throw new InvalidOperationException("网页重定向次数过多。");
    }
    static string Clean(string s)=>Regex.Replace(WebUtility.HtmlDecode(s??""),@"\s+"," ").Trim();
    internal static async Task<string> Read(string url,CancellationToken token){
        var (body,uri)=await Get(url,token);
        var doc=new HtmlDocument();doc.LoadHtml(body);
        var root=doc.DocumentNode;
        foreach(var n in root.Descendants().Where(n=>n.Name is "script" or "style" or "noscript" or "svg" or "iframe" or "nav" or "footer" or "template").ToList())n.Remove();
        string title=Clean(root.SelectSingleNode("//title")?.InnerText);
        var main=root.SelectSingleNode("//article")??root.SelectSingleNode("//main")??root.SelectSingleNode("//body")??root;
        string text=string.Join("\n",main.Descendants().Where(n=>n.Name is "h1" or "h2" or "h3" or "p" or "pre" or "li" or "tr").Select(n=>Clean(n.InnerText)).Where(s=>s.Length>0).Distinct());
        if(text.Length<60)text=Clean(main.InnerText);
        if(text.Length==0)text="没有提取到文本，可试试「/浏览 网址」加载动态页面。";
        return title+"\n"+uri+"\n\n"+Paths.Clip(text,14000);
    }
    internal static async Task<string> Search(string query,CancellationToken ct,List<string> destinations=null){
        string q=Uri.EscapeDataString(Paths.Clip(query,300));
        var hits=new List<string>();
        void Add(string title,string url,string snippet){
            if(hits.Count>=7||string.IsNullOrWhiteSpace(title))return;
            try{
                var uri=Address(url);
                destinations?.Add(uri.AbsoluteUri);
                hits.Add($"{hits.Count+1}. {Paths.Clip(Clean(title),120)}\n{Paths.Clip(Clean(snippet),240)}\n{uri.AbsoluteUri}");
            }catch(InvalidOperationException){}
        }
        try{
            var (html,_)=await Get("https://html.duckduckgo.com/html/?q="+q,ct);
            var doc=new HtmlDocument();doc.LoadHtml(html);
            foreach(var a in doc.DocumentNode.Descendants("a").Where(a=>a.HasClass("result__a"))){
                var href=WebUtility.HtmlDecode(a.GetAttributeValue("href",""));
                var match=Regex.Match(href,@"[?&]uddg=([^&]+)");
                if(match.Success)href=WebUtility.UrlDecode(match.Groups[1].Value);
                var snip=a.Ancestors().FirstOrDefault(x=>x.HasClass("result__body"))?.Descendants().FirstOrDefault(x=>x.HasClass("result__snippet"));
                Add(a.InnerText,href,snip?.InnerText);
            }
        }catch(Exception) when(!ct.IsCancellationRequested){}
        ct.ThrowIfCancellationRequested();
        if(hits.Count==0){
            var (rss,_)=await Get("https://www.bing.com/search?format=rss&q="+q,ct);
            var doc=XDocument.Parse(rss);
            foreach(var n in doc.Descendants("item"))Add(n.Element("title")?.Value,n.Element("link")?.Value,n.Element("description")?.Value);
        }
        return hits.Count==0?"没有收到可用的搜索结果，请换个关键词。":"联网搜索  ·  "+query+"\n\n"+string.Join("\n\n",hits)+"\n\n发送「/网页 1」读取第一条，或用「/浏览 1」在后台打开。";
    }
}

// WebView2 is hosted off-screen by StellarChat. A private profile keeps it separate from the user's browsers.
internal sealed class AgentBrowser {
    CoreWebView2Controller controller;
    CoreWebView2Environment environment;
    readonly List<string> links=new();
    readonly Stack<string> history=new();
    internal async Task<string> Search(string query,CancellationToken ct){
        var results=new List<string>();
        links.Clear();
        var text=await AgentWeb.Search(query,ct,results);
        ct.ThrowIfCancellationRequested();links.AddRange(results);return text;
    }
    internal string Destination(string input){
        if(int.TryParse(input,out int n))return n>=1&&n<=links.Count?links[n-1]:throw new InvalidOperationException("请使用上一页列出的链接编号。");
        if(input=="返回")return history.Count>0?history.Peek():throw new InvalidOperationException("没有可返回的页面。");
        if(input is "" or "内容")return controller?.CoreWebView2.Source??throw new InvalidOperationException("请先发送「/浏览 https://example.org」。");
        return AgentWeb.Address(input).AbsoluteUri;
    }
    internal void Close(){
        controller?.Close();controller=null;history.Clear();links.Clear();
    }
    async Task Start(nint parent){
        environment??=await CoreWebView2Environment.CreateAsync(null,Paths.D(@"cache\agent-web"));
        var options=environment.CreateCoreWebView2ControllerOptions();options.IsInPrivateModeEnabled=true;options.ProfileName="StellarAgent";
        controller=await environment.CreateCoreWebView2ControllerAsync(parent,options);
        controller.IsVisible=false;controller.Bounds=new System.Drawing.Rectangle(0,0,1180,780);
        var page=controller.CoreWebView2;
        page.IsMuted=true;page.Settings.AreDevToolsEnabled=false;page.Settings.AreDefaultScriptDialogsEnabled=false;
        page.Settings.AreHostObjectsAllowed=false;page.Settings.IsWebMessageEnabled=false;page.Settings.IsPasswordAutosaveEnabled=false;page.Settings.IsGeneralAutofillEnabled=false;
        page.NewWindowRequested+=(_,e)=>e.Handled=true;
        page.DownloadStarting+=(_,e)=>e.Cancel=true;
        page.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        page.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
        page.NavigationStarting+=(_,e)=>{try{AgentWeb.Address(e.Uri);}catch{e.Cancel=true;}};
        page.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        var current=controller;
        var env=environment;
        var hosts=new Dictionary<string,Task<bool>>(StringComparer.OrdinalIgnoreCase);
        async Task<bool> IsPublic(string host){
            try{
                using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var ips=await Dns.GetHostAddressesAsync(host,limit.Token);
                return ips.Length>0&&ips.All(AgentWeb.PublicAddress);
            }catch{return false;}
        }
        page.WebResourceRequested+=async(_,e)=>{
            if(e.Request.Uri.StartsWith("data:")||e.Request.Uri.StartsWith("blob:"))return;
            var deferral=e.GetDeferral();
            try{
                string host=AgentWeb.Address(e.Request.Uri).DnsSafeHost;
                if(hosts.Count>256)hosts.Clear();
                if(!hosts.TryGetValue(host,out var allowed))hosts[host]=allowed=IsPublic(host);
                if(!await allowed&&current==controller)e.Response=env.CreateWebResourceResponse(null,403,"Blocked","");
            }catch{
                try{e.Response=env.CreateWebResourceResponse(null,403,"Blocked","");}catch{}
            }finally{try{deferral.Complete();}catch{}}
        };
    }
    internal async Task<string> Browse(nint parent,string input,CancellationToken token){
        string destination=Destination(input);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(35));
        var ct=timeout.Token;
        try{
            var ips=await Dns.GetHostAddressesAsync(AgentWeb.Address(destination).DnsSafeHost,ct);
            if(ips.Length==0||!ips.All(AgentWeb.PublicAddress))throw new InvalidOperationException("仅可打开公共网页。");
            if(controller==null)await Start(parent);
            ct.ThrowIfCancellationRequested();
            var page=controller.CoreWebView2;
            if(input is not ("" or "内容")){
                string previous=page.Source;
                var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                void Done(object s,CoreWebView2NavigationCompletedEventArgs e)=>ready.TrySetResult(e.IsSuccess);
                page.NavigationCompleted+=Done;
                try{
                    page.Navigate(destination);
                    if(!await ready.Task.WaitAsync(ct))throw new InvalidOperationException("后台浏览器未能打开这个页面。");
                }finally{page.NavigationCompleted-=Done;}
                if(input=="返回")history.Pop();else if(previous.StartsWith("http"))history.Push(previous);
                await Task.Delay(800,ct);
            }
            string raw=await page.ExecuteScriptAsync("""
                (()=>({title:document.title.slice(0,180),text:(document.body?.innerText||'').slice(0,10000),
                links:Array.from(document.links).filter(a=>/^https?:/.test(a.href)&&a.innerText.trim()&&a.href.length<1500)
                .slice(0,18).map(a=>[a.innerText.trim().slice(0,65),a.href])}))()
                """).WaitAsync(ct);
            using var data=JsonDocument.Parse(raw);
            var root=data.RootElement;
            var output=new StringBuilder("后台浏览  ·  "+root.GetProperty("title").GetString()+"\n"+page.Source+"\n\n"+root.GetProperty("text").GetString()+"\n");
            links.Clear();
            foreach(var pair in root.GetProperty("links").EnumerateArray()){
                links.Add(pair[1].GetString());output.AppendLine($"\n[{links.Count}] {pair[0].GetString()}");
            }
            if(links.Count>0)output.AppendLine("发送「/浏览 1」跟随链接，或「/浏览 返回」。");
            return output.ToString();
        }catch{Close();throw;}
    }
}
