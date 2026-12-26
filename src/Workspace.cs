using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Aemeath;

internal sealed class Workspace {
    const int MaxText=24000;
    internal readonly string Root;
    readonly bool full;
    internal Workspace(string folder,WorkPermission permission,bool listing=false){
        if(string.IsNullOrEmpty(folder)||!Regex.IsMatch(folder,@"^[A-Za-z]:[\\/]")||folder.AsSpan(2).Contains(':'))
            throw new InvalidOperationException("请选择本机工作文件夹，或指定绝对路径。");
        Root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if((!listing&&Root==Path.GetPathRoot(Root))||Root.StartsWith(@"\\")||Root.AsSpan(2).Contains(':')||NetworkDrive(Root))throw new InvalidOperationException("请选择本机的具体工作文件夹。");
        full=permission==WorkPermission.Full;
        CheckChain(Root);
        if(!Directory.Exists(Root))throw new InvalidOperationException("找不到文件夹或无权访问。请核对路径。");
    }
    internal static string Folder(string requested,string configured,WorkPermission mode){
        requested=requested.Trim().Trim('"','“','”','「','」');
        if(requested.Length==0)requested=configured??"";
        if(requested.Length==0)throw new InvalidOperationException("请指定文件夹，或在工作台选择工作区。");
        if(!Path.IsPathFullyQualified(requested)&&string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException("请先选工作区，或输入盘符开头的完整路径。");
        string path=Path.TrimEndingDirectorySeparator(Path.IsPathFullyQualified(requested)?Path.GetFullPath(requested):Path.GetFullPath(requested,configured));
        if(!Regex.IsMatch(path,@"^[A-Za-z]:\\")||path.AsSpan(2).Contains(':'))throw new InvalidOperationException("仅支持本机磁盘。");
        if(mode==WorkPermission.Workspace&&!string.IsNullOrEmpty(configured)){
            string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
            if(!path.Equals(root,StringComparison.OrdinalIgnoreCase)&&!path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("超出工作区，未读取。请在工作台重新选择文件夹。");
        }
        return path;
    }
    internal string ListDirectory(CancellationToken ct){
        var entries=new List<(bool Folder,string Name)>();
        bool truncated=false;
        foreach(var item in new DirectoryInfo(Root).EnumerateFileSystemInfos()){
            ct.ThrowIfCancellationRequested();
            if((item.Attributes&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
            if(entries.Count>=5000){truncated=true;break;}
            entries.Add((item is DirectoryInfo,item.Name+((item.Attributes&FileAttributes.ReparsePoint)!=0?"  (链接)":"")));
        }
        int folders=entries.Count(i=>i.Folder);
        string summary=$"仅列举目录第一层  {Root}\n{(truncated?"前 5000 项中有 ":"")}{folders} 个文件夹，{entries.Count-folders} 个文件。"+
            "\n文件数只统计直接放在这一层的普通文件，子目录均未进入，内部情况未知。";
        var sorted=entries.OrderByDescending(i=>i.Folder).ThenBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase);
        return summary+"\n"+string.Join("\n",sorted.Take(100).Select(i=>(i.Folder?"文件夹名  ":"普通文件名  ")+i.Name))+
            (entries.Count>100?"\n仅返回前 100 项。":"");
    }
    static bool NetworkDrive(string path)=>new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network;
    static void CheckChain(string path){
        for(string p=path;!string.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            try{
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("不能通过链接、联接点或云占位符操作文件。");
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    internal string Resolve(string name,bool output=false){
        name=name.Trim().Trim('"','“','”','「','」');
        if(name==""||name.StartsWith(@"\\")||name.StartsWith("//")||name.Any(char.IsControl)||name.Contains("://")||
           name.Split('\\','/').Any(s=>s.EndsWith(' ')||s.EndsWith('.')&&s is not ("." or "..")))
            throw new InvalidOperationException("请提供一个本机文件名。");
        string path=Path.GetFullPath(name,Root);
        if(path.StartsWith(@"\\")||path.AsSpan(2).Contains(':')||NetworkDrive(path)||
           !full&&!path.StartsWith(Path.EndsInDirectorySeparator(Root)?Root:Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("文件超出了工作区，未操作。请重新选择文件夹。");
        CheckChain(path);
        var leaf=Path.GetFileName(path);
        if(!Allowed(leaf,output))throw new InvalidOperationException(output?"请选择 .txt、.md、.docx 或支持的源码文件。可执行程序需从源码编译。":"请选择常用文本、PDF、CSV、Word、Excel 或 PowerPoint 文件。");
        if(output){
            if(!Directory.Exists(Path.GetDirectoryName(path)))throw new InvalidOperationException("目标文件夹不存在。");
            if(File.Exists(path))throw new InvalidOperationException("同名文件已存在，请换一个名字。原件没有被覆盖。");
        }else if(!File.Exists(path))throw new InvalidOperationException("工作区没有这个文件。可以先用「/找文件 关键词」。");
        return path;
    }
    static bool Source(string ext)=>ext is ".cs" or ".csproj" or ".xaml" or ".cpp" or ".c" or ".h" or ".hpp" or
        ".py" or ".go" or ".rs" or ".java" or ".js" or ".ts" or ".tsx" or ".jsx" or ".vue" or ".html" or ".css";
    static bool Allowed(string leaf,bool output){
        if(leaf.StartsWith('.')||leaf.StartsWith("~$")||Regex.IsMatch(leaf,@"^(?:COM\d|LPT\d|CON|NUL|PRN|AUX)\.",RegexOptions.IgnoreCase))return false;
        string ext=Path.GetExtension(leaf).ToLowerInvariant();
        return ext is ".txt" or ".md" or ".docx"||Source(ext)||!output&&ext is ".csv" or ".tsv" or ".log" or ".xlsx" or ".pptx" or ".json" or ".xml" or ".pdf" or ".ini" or ".yml" or ".yaml" or ".ps1" or ".sln" or ".toml";
    }
    internal string Search(string query,bool content,CancellationToken token){
        query=query.Trim();
        if(content&&query.Length==0)throw new InvalidOperationException("告诉我想查找的文字。");
        var list=new List<string>();
        var options=new EnumerationOptions{IgnoreInaccessible=true,ReturnSpecialDirectories=false,RecurseSubdirectories=false,
            AttributesToSkip=FileAttributes.Hidden|FileAttributes.ReparsePoint|FileAttributes.System};
        var pending=new Queue<string>();pending.Enqueue(Root);
        int count=0,scanned=0;bool limit=false;long remaining=24*1024*1024;
        while(pending.Count>0&&!limit){
            var dir=pending.Dequeue();CheckChain(dir);
            foreach(var file in Directory.EnumerateFileSystemEntries(dir,"*",options)){
                token.ThrowIfCancellationRequested();
                if(++count>3000||list.Count>=30){limit=true;break;}
                string leaf=Path.GetFileName(file);
                if(ToolContract.ExcludedRoots.Contains(leaf,StringComparer.OrdinalIgnoreCase)||leaf=="node_modules")continue;
                if(Directory.Exists(file)){pending.Enqueue(file);continue;}
                if(content&&!Allowed(leaf,false))continue;
                string relative=Path.GetRelativePath(Root,file);
                if(!content){
                    if(query is "" or "*"||relative.Contains(query,StringComparison.OrdinalIgnoreCase)||
                       System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(query,leaf,true))list.Add(relative);
                    continue;
                }
                if(++scanned>100){limit=true;break;}
                try{
                    if(Path.GetExtension(leaf).ToLowerInvariant() is ".pdf" or ".xlsx" or ".docx" or ".pptx"||query.Contains('\n')||query.Contains('\r')){
                        string body=Read(relative);
                        int i=body.IndexOf(query,StringComparison.OrdinalIgnoreCase);
                        if(i>=0)list.Add(relative+"  ·  "+Paths.Clip(body[Math.Max(0,i-18)..].ReplaceLineEndings(" "),78));
                        continue;
                    }
                    using var handle=File.Open(Resolve(relative),FileMode.Open,FileAccess.Read,FileShare.Read);
                    if(handle.Length>12*1024*1024)continue;
                    if(handle.Length>remaining){limit=true;break;}
                    remaining-=handle.Length;
                    using var reader=new StreamReader(handle,new UTF8Encoding(false,true),true);
                    int line=0;
                    while(reader.ReadLine() is string value){
                        if((++line&255)==0)token.ThrowIfCancellationRequested();
                        if(value.Contains('\0'))break;
                        int start=value.IndexOf(query,StringComparison.OrdinalIgnoreCase);
                        if(start<0)continue;
                        list.Add(relative+"  ·  第 "+line+" 行  "+Paths.Clip(value[Math.Max(0,start-18)..],90));
                        break;
                    }
                }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException or InvalidDataException or DecoderFallbackException){}
            }
        }
        return (list.Count==0?"这次检索没有匹配项。":$"我找到了 {list.Count} 项。\n"+string.Join("\n",list))+
            (limit?"\n已到检索上限，可以缩小文件夹范围。":"")+(content?"\n文本文件返回首个命中行，每份最多 12 MiB、合计 24 MiB。文档和跨行检索每份最多 24000 字，跳过无法读取的文件。":"");
    }
    static XElement Xml(ZipArchiveEntry entry,ref long left){
        if(entry==null||entry.Length>left)throw new InvalidDataException("文档格式不完整或内容过大。");
        left-=entry.Length;
        using var s=entry.Open();
        using var reader=XmlReader.Create(s,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=6000000});
        return XElement.Load(reader);
    }
    static string Text(XElement e)=>string.Concat(e.Descendants().Where(x=>x.Name.LocalName=="t").Select(x=>x.Value));
    static string Office(Stream input,string ext){
        using var z=new ZipArchive(input,ZipArchiveMode.Read);
        long left=9000000;
        var text=new StringBuilder();
        if(ext==".xlsx"){
            var shared=z.GetEntry("xl/sharedStrings.xml");
            var strings=shared==null?Array.Empty<string>():Xml(shared,ref left).Elements().Where(e=>e.Name.LocalName=="si").Select(Text).ToArray();
            foreach(var sheet in z.Entries.Where(e=>Regex.IsMatch(e.FullName,@"^xl/worksheets/sheet\d+\.xml$")).OrderBy(x=>x.FullName.Length).ThenBy(x=>x.FullName)){
                text.AppendLine("【"+sheet.Name+"】");
                foreach(var row in Xml(sheet,ref left).Descendants().Where(e=>e.Name.LocalName=="row")){
                    foreach(var cell in row.Elements().Where(c=>c.Name.LocalName=="c")){
                        string v=cell.Elements().FirstOrDefault(x=>x.Name.LocalName=="v")?.Value??Text(cell);
                        if((string)cell.Attribute("t")=="s"&&int.TryParse(v,out var i)&&i>=0&&i<strings.Length)v=strings[i];
                        text.Append((string)cell.Attribute("r")).Append('=').Append(v).Append('\t');
                        if(text.Length>MaxText)return text.ToString();
                    }
                    text.AppendLine();if(text.Length>MaxText)return text.ToString();
                }
            }
        }else{
            var parts=z.Entries.Where(e=>ext==".docx"?e.FullName=="word/document.xml":Regex.IsMatch(e.FullName,@"^ppt/slides/slide\d+\.xml$"))
                .OrderBy(x=>x.FullName.Length).ThenBy(x=>x.FullName);
            foreach(var part in parts){
                if(ext==".pptx")text.AppendLine("【"+part.Name+"】");
                foreach(var para in Xml(part,ref left).Descendants().Where(e=>e.Name.LocalName=="p")){
                    text.AppendLine(Text(para));if(text.Length>MaxText)return text.ToString();
                }
            }
        }
        return text.ToString();
    }
    // Agent text reads page by line, even past the short preview used by a
    // one-off query. Keep the continuation marker inside the observation budget.
    internal string ReadPage(string name,int offset,int limit,CancellationToken token){
        string path=Resolve(name);
        if(Path.GetExtension(path).ToLowerInvariant() is ".pdf" or ".docx" or ".pptx" or ".xlsx"){
            if(offset>1)return "此文档只支持摘要读取。请改用检索，或在报告中标明未读完。";
            return Read(name);
        }
        if(offset<=0)offset=1;
        if(limit<=0)limit=80;
        using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length>12*1024*1024)throw new InvalidOperationException("文件超过 12 MiB，请先拆分。");
        using var reader=new StreamReader(stream,new UTF8Encoding(false,true),true);
        var text=new StringBuilder();
        int next=1;
        while(next<offset){
            if((next&255)==0)token.ThrowIfCancellationRequested();
            if(reader.ReadLine()==null)return "已到文件末尾，共 "+(next-1)+" 行。无需继续读取。";
            next++;
        }
        while(next-offset<limit){
            token.ThrowIfCancellationRequested();
            string line=reader.ReadLine();
            if(line==null)return text.Length==0?"已到文件末尾，共 "+(next-1)+" 行。":text.ToString().TrimEnd();
            if(line.Contains('\0'))throw new InvalidOperationException("没有提取到可读正文。");
            if(line.Length>1300)line=line[..1300]+" …[长行已截断]";
            if(text.Length+line.Length>1550)break;
            text.Append(next++).Append("  ").AppendLine(line);
        }
        if(!reader.EndOfStream||next-offset<limit)text.Append("[未读完，下一页 offset=").Append(next).Append(']');
        return text.ToString().TrimEnd();
    }
    internal string Read(string name){
        var path=Resolve(name);
        using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length>12*1024*1024)throw new InvalidOperationException("文件超过 12 MiB，请先拆分。");
        string ext=Path.GetExtension(path).ToLowerInvariant();
        string text;
        if(ext==".pdf"){
            using var pdf=UglyToad.PdfPig.PdfDocument.Open(stream);
            var pages=new StringBuilder();
            foreach(var page in pdf.GetPages()){
                pages.AppendLine(UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page));
                if(pages.Length>MaxText)break;
            }
            text=pages.ToString();
        }
        else if(ext is ".docx" or ".pptx" or ".xlsx")text=Office(stream,ext);
        else{
            using var r=new StreamReader(stream,new UTF8Encoding(false,true),true);
            char[] b=new char[MaxText+1];int n=r.ReadBlock(b,0,b.Length);text=new string(b,0,n);
        }
        if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("没有提取到可读正文。");
        return text.Length>MaxText?Paths.Clip(text,MaxText)+"\n[正文未完整读取]":text.Trim();
    }
    internal string ReplaceOnce(string name,string before,string after){
        var path=Resolve(name);
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is not (".txt" or ".md")&&!Source(ext)||new FileInfo(path).Length>1024*1024)
            throw new InvalidOperationException("替换仅限 1 MiB 以内的 UTF-8 文本、Markdown 和支持的源码文件。");
        if(string.IsNullOrWhiteSpace(before)||string.IsNullOrWhiteSpace(after)||before==after)
            throw new InvalidOperationException("请指定不同的原文与新文字。");
        var utf=new UTF8Encoding(false,true);
        var original=File.ReadAllBytes(path);
        string text=utf.GetString(original);
        if(text.Contains('\0'))throw new InvalidOperationException("请使用 UTF-8 文本。");
        int pos=text.IndexOf(before,StringComparison.Ordinal);
        if(pos<0||text.LastIndexOf(before,StringComparison.Ordinal)!=pos)
            throw new InvalidOperationException("请提供在文件中恰好出现一次的原文，未修改文件。");
        var dir=Path.GetDirectoryName(path);
        // A backup ending in .cs would also be compiled by SDK-style projects.
        string backupName=Path.GetFileNameWithoutExtension(path)+".修改前-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+Path.GetExtension(path);
        string backup=Resolve(Path.Combine(dir,Source(ext)?backupName+".txt":backupName),true);
        string temp=Path.Combine(dir,Path.GetRandomFileName());
        bool created=false;
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                stream.Write(utf.GetBytes(text[..pos]+after+text[(pos+before.Length)..]));
                stream.Flush(true);
            }
            if(!File.ReadAllBytes(Resolve(path)).AsSpan().SequenceEqual(original))throw new InvalidOperationException("文件刚刚发生了变化，请重新读取。");
            File.Replace(temp,path,backup);created=false;
            return backup;
        }finally{if(created)File.Delete(temp);}
    }
    internal string Write(string name,string body){
        if(string.IsNullOrWhiteSpace(body))throw new InvalidOperationException("没有可写入的正文。");
        var path=Resolve(name,true);
        using var bytes=new MemoryStream();
        if(path.EndsWith(".docx",StringComparison.OrdinalIgnoreCase)){
            using var zip=new ZipArchive(bytes,ZipArchiveMode.Create,true);
            void Part(string entry,string value){
                using var w=new StreamWriter(zip.CreateEntry(entry).Open(),new UTF8Encoding(false));w.Write(value);
            }
            Part("[Content_Types].xml","""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Part("_rels/.rels","""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            XElement Para(string raw,int i){
                string line=raw.TrimEnd();
                bool heading=i==0||line.StartsWith('#');
                return new XElement(w+"p",new XElement(w+"pPr",new XElement(w+"spacing",new XAttribute(w+"after",heading?220:110),new XAttribute(w+"line",375))),
                    new XElement(w+"r",new XElement(w+"rPr",new XElement(w+"rFonts",new XAttribute(w+"eastAsia","微软雅黑")),
                    heading?new XElement(w+"b"):null,new XElement(w+"sz",new XAttribute(w+"val",i==0?34:heading?27:22))),
                    new XElement(w+"t",new XAttribute(XNamespace.Xml+"space","preserve"),line.TrimStart('#').TrimStart())));
            }
            var doc=new XElement(w+"document",new XAttribute(XNamespace.Xmlns+"w",w),new XElement(w+"body",body.ReplaceLineEndings("\n").Split('\n').Select(Para)));
            Part("word/document.xml",doc.ToString(SaveOptions.DisableFormatting));
        }else bytes.Write(Encoding.UTF8.GetBytes(body));
        using var target=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        bytes.Position=0;bytes.CopyTo(target);target.Flush(true);
        return Path.GetFileName(path);
    }
}
