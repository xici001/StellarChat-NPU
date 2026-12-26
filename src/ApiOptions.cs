using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Aemeath;

internal sealed class ApiOptions {
    public bool Enabled {get;set;}
    public string Address {get;set;}="";
    public string Model {get;set;}="";
    public string ProtectedKey {get;set;}="";
    public bool Stream {get;set;}=true;
    public bool ShareHistory {get;set;}
    public bool AllowImage {get;set;}
    internal bool HasKey=>!string.IsNullOrEmpty(ProtectedKey);
    internal static Uri Endpoint(string input,bool exact=false){
        if(!Uri.TryCreate(input?.Trim(),UriKind.Absolute,out var uri)||uri.UserInfo!=""||uri.Query!=""||uri.Fragment!=""||
           (uri.Scheme!=Uri.UriSchemeHttps&&!(uri.Scheme==Uri.UriSchemeHttp&&uri.IsLoopback)))
            throw new InvalidOperationException("请填 HTTPS 地址，本机回环地址可用 HTTP。不要在地址中填写密钥或查询参数。");
        if(exact)return uri;
        string path=uri.AbsolutePath.TrimEnd('/');
        if(path.Length==0)path="/v1";
        if(!path.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase))path+="/chat/completions";
        return new Uri(uri.GetLeftPart(UriPartial.Authority)+path);
    }
    // Bind the saved credential to this Windows user and this exact endpoint.
    static byte[] Entropy(string url)=>Encoding.UTF8.GetBytes("StellarChat.ChatCompletions\n"+url);
    internal ApiOptions Create(string address,string model,string key,bool clear,bool stream,bool history,bool image,bool exact=false){
        string url=Endpoint(address,exact).AbsoluteUri;
        model=model.Trim();key=key.Trim();
        if(!exact&&model.Length==0||model.Any(char.IsControl))throw new InvalidOperationException("请输入接口提供的模型 ID。");
        if(key.Any(c=>c<'!'||c>'~'))throw new InvalidOperationException("密钥包含空格或无效字符，请检查。");
        if(clear&&key!="")throw new InvalidOperationException("更换密钥时请取消勾选清除密钥。");
        if(!clear&&HasKey&&url!=Address&&key.Length==0)
            throw new InvalidOperationException("接口地址已改变。请输入新密钥，或勾选清除密钥使用无密钥接口。");
        string locked=clear?"":ProtectedKey;
        if(key.Length>0){
            byte[] plain=Encoding.UTF8.GetBytes(key);
            try{locked=Convert.ToBase64String(ProtectedData.Protect(plain,Entropy(url),DataProtectionScope.CurrentUser));}
            catch(CryptographicException){throw new InvalidOperationException("Windows 无法保存密钥，请检查当前账户。");}
            finally{CryptographicOperations.ZeroMemory(plain);}
        }
        return new ApiOptions{Enabled=true,Address=url,Model=model,ProtectedKey=locked,Stream=stream,ShareHistory=history,AllowImage=image};
    }
    internal void Authorize(HttpRequestMessage request){
        if(!HasKey)return;
        try{
            byte[] key=ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey),
                Entropy(request.RequestUri.AbsoluteUri),DataProtectionScope.CurrentUser);
            try{request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Encoding.UTF8.GetString(key));}
            finally{CryptographicOperations.ZeroMemory(key);}
        }catch(Exception ex) when(ex is CryptographicException or FormatException or ArgumentException){
            throw new InvalidOperationException("当前账户无法读取此接口的密钥，请重新填写或清除密钥。");
        }
    }
}
