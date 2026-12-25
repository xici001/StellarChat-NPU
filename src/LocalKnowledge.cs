namespace Aemeath;

internal static class LocalKnowledge {
    static string[] Terms(string text){
        var terms=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(Match part in Regex.Matches(text,@"[\u3400-\u9fff]+|[a-zA-Z\d_-]+")){
            string word=part.Value;
            if(word[0]<'\u3400'||word.Length<3)terms.Add(word);
            else for(int i=0;i<word.Length-1;i++)terms.Add(word.Substring(i,2));
        }
        return terms.Take(48).ToArray();
    }
    internal static string Find(string root,string query,Semantic vectors,CancellationToken token){
        var space=new Workspace(root,WorkPermission.Workspace);
        var terms=Terms(query);
        if(terms.Length==0)return "请给出要查找的关键词。";
        var hits=new List<(string file,int offset,string text,double match)>();
        var options=new EnumerationOptions{AttributesToSkip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint,
            IgnoreInaccessible=true,RecurseSubdirectories=true,MaxRecursionDepth=12};
        int count=0,skip=0,walked=0;
        bool capped=false;
        foreach(string path in Directory.EnumerateFiles(space.Root,"*",options)){
            token.ThrowIfCancellationRequested();
            if(++walked>3000||count>=120){capped=true;break;}
            if(!Regex.IsMatch(path,@"\.(txt|md|csv|tsv|docx|xlsx|pptx|pdf|html|log)$",RegexOptions.IgnoreCase))continue;
            var file=Path.GetRelativePath(space.Root,path);
            string body;
            try{body=space.Read(file);}catch(Exception e) when(e is not OperationCanceledException){skip++;continue;}
            count++;
            for(int pos=0;pos<body.Length;pos+=360){
                var chunk=body.Substring(pos,Math.Min(body.Length-pos,430));
                double score=terms.Count(t=>chunk.Contains(t,StringComparison.OrdinalIgnoreCase))/(double)terms.Length;
                if(chunk.Contains(query,StringComparison.OrdinalIgnoreCase))score+=1;
                if(terms.Any(t=>file.Contains(t,StringComparison.OrdinalIgnoreCase)))score+=0.25;
                hits.Add((file,pos,chunk,score));
            }
        }
        if(hits.Count==0)return $"没有提取到可检索正文。跳过了 {skip} 份文件。";
        var q=vectors.Encode(query,true);
        var ranked=hits.OrderByDescending(h=>h.match).Take(16).Select(h=>{
            token.ThrowIfCancellationRequested();
            double semantic=q==null?0:Semantic.Score(q,Semantic.Pack(vectors.Encode(h.text)));
            return (h.file,h.offset,h.text,score:h.match+semantic*0.6,valid:h.match>0||semantic>0.55);
        }).Where(x=>x.valid).OrderByDescending(x=>x.score).Take(5).ToList();
        var output=new StringBuilder($"本地知识库  ·  已读取 {count} 份，跳过 {skip} 份"+(capped?"（达到上限）":"")+"\n");
        if(ranked.Count==0)output.Append("没有找到足够相关的资料。");
        int i=0;
        foreach(var hit in ranked){
            output.Append($"\n[{++i}] {hit.file}  ·  第 {hit.offset+1} 字起\n").AppendLine(hit.text.Trim());
        }
        return output.ToString().TrimEnd();
    }
}
