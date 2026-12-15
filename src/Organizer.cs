using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

namespace QiKey {
    internal sealed class Draft {
        internal string Note="", Login="", Secret="";
    }
    internal enum Role { none,note,login,password }
    internal enum Shape { word,mail,number,mixed,han }
    internal sealed class Piece {
        internal int Id,Line;
        internal Role Label;
        internal Shape Kind;
        internal string Raw;
    }
    internal static class Organizer {
        internal const string Endpoint="https://api.deepseek.com/chat/completions";
        static readonly Regex marker=new Regex(
            @"(?:(?<![a-z0-9])(?<n>备注|名称|用途|平台|网站|应用|站点|note|title|site)|(?<![a-z0-9])(?<u>登录账号|登录名|用户名|帐号|账号|账户|手机号|手机|邮箱|account|user(?:name)?|login|email)|(?<![a-z0-9])(?<p>登录密码|密码|口令|密钥|password|pass|pwd))\s*(?:[:：=]|是|为|\s)\s*",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
        static readonly Regex token=new Regex("\"[^\"]*\"|“[^”]*”|‘[^’]*’|[^\\s，,、；;]+");
        internal static List<Piece> Split(string text) {
            if(String.IsNullOrWhiteSpace(text))throw new RuleException("先输入一段文字。");
            if(text.Length>24000)throw new RuleException("内容过长，请分批整理。");
            var result=new List<Piece>();
            int line=0;
            foreach(string raw in text.Replace("\r\n","\n").Replace('\r','\n').Split('\n')) {
                string s=raw.Trim();line++;
                if(s=="")continue;
                var matches=marker.Matches(s);
                int until=matches.Count==0?s.Length:matches[0].Index;
                foreach(Match m in token.Matches(s.Substring(0,until))) {
                    if(m.Value=="|" || m.Value=="-" || m.Value=="—")continue;
                    Push(result,line,Role.none,m.Value);
                }
                for(int i=0;i<matches.Count;i++) {
                    Match key=matches[i];
                    int start=key.Index+key.Length,end=i+1==matches.Count?s.Length:matches[i+1].Index;
                    string v=s.Substring(start,end-start).Trim();
                    if(i+1<matches.Count && v.Length>0 && "，,；;、|".Contains(v.Last()))
                        v=v.Substring(0,v.Length-1).TrimEnd();
                    var label=key.Groups["n"].Success?Role.note:key.Groups["u"].Success?Role.login:Role.password;
                    if(v.Length==0)throw new RuleException("有标签缺少内容，请补全后重试。");
                    Push(result,line,label,v);
                }
            }
            if(result.Count==0 || result.Count>180)throw new RuleException("需要 1 至 180 个有效片段，请检查或分批整理。");
            return result;
        }
        static void Push(List<Piece> list,int line,Role label,string v) {
            v=v.Trim();
            if(v.Length>=2 && ((v.First()=='“' && v.Last()=='”') || (v.First()=='‘' && v.Last()=='’') ||
                (v.First()=='"' && v.Last()=='"'))) v=v.Substring(1,v.Length-2);
            if(v.Length==0)return;
            Shape shape=v.Contains("@") && v.Contains(".")?Shape.mail:
                v.All(Char.IsDigit)?Shape.number:v.Any(c=>c>=0x4E00 && c<=0x9FFF)?Shape.han:
                v.Any(c=>!Char.IsLetterOrDigit(c))?Shape.mixed:Shape.word;
            list.Add(new Piece{Id=list.Count+1,Line=line,Label=label,Kind=shape,Raw=v});
        }
        static Draft Guess(List<Piece> parts) {
            Func<Role,Piece> labeled=r=>parts.FirstOrDefault(p=>p.Label==r);
            var note=labeled(Role.note);var login=labeled(Role.login);var pass=labeled(Role.password);
            var free=parts.Where(p=>p.Label==Role.none).ToList();
            Func<Func<Piece,bool>,Piece> take=pred=>{var p=free.FirstOrDefault(pred);if(p!=null)free.Remove(p);return p;};
            if(login==null)login=take(p=>p.Kind==Shape.mail || p.Kind==Shape.number && p.Raw.Length>=10);
            if(note==null && free.Count>((login==null?1:0)+(pass==null?1:0)))
                note=take(p=>p.Kind==Shape.han)??take(p=>p.Kind==Shape.word)??take(p=>true);
            if(pass==null && free.Count>1)pass=take(p=>p.Kind==Shape.mixed);
            if(login==null)login=take(p=>true);
            if(pass==null)pass=take(p=>true);
            if(note!=null)free.Insert(0,note);
            return new Draft{Note=String.Join(" ",free.Select(p=>p.Raw)),Login=login==null?"":login.Raw,Secret=pass==null?"":pass.Raw};
        }
        internal static List<Draft> Local(List<Piece> parts) {
            var group=new List<Piece>();var result=new List<Draft>();
            foreach(var p in parts) {
                bool complete=group.Any(x=>x.Label==Role.login)&&group.Any(x=>x.Label==Role.password);
                if(group.Count>0 && ((p.Label!=Role.none && group.Any(x=>x.Label==p.Label)) ||
                    (p.Line!=group.Last().Line && (complete && p.Label!=Role.note ||
                        group.Count>=2 && group.All(x=>x.Label==Role.none))) ||
                    (group.Count>=3 && group.All(x=>x.Label==Role.none) && p.Label==Role.none))) {
                    result.Add(Guess(group));group.Clear();
                }
                group.Add(p);
            }
            if(group.Count>0)result.Add(Guess(group));return result;
        }
        static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=131072,RecursionLimit=12};}
        // Only allowlisted enums and numeric positions cross this boundary. Never serialize Piece or Draft.
        internal static string Request(List<Piece> parts) {
            const string prompt="按输入片段的行号、顺序、标记和粗略类型划分多条登录记录。只返回 json 对象。示例 {\"records\":[{\"note\":[1],\"login\":2,\"password\":3}]}。字段值只能是整数编号，note 可为空数组。每个编号必须且只能使用一次，严格遵守 label，none 表示未标记。禁止编造。";
            var descriptors=parts.Select(p=>new{id=p.Id,line=p.Line,label=p.Label.ToString(),shape=p.Kind.ToString()}).ToArray();
            return Json().Serialize(new {
                model="deepseek-flash",thinking=new{type="disabled"},response_format=new{type="json_object"},
                max_tokens=4096,stream=false,
                messages=new[]{new {role="system",content=prompt},new {role="user",content=Json().Serialize(descriptors)}}
            });
        }
        static Dictionary<string,object> Obj(object value){return (Dictionary<string,object>)value;}
        internal static List<Draft> Parse(List<Piece> parts,string reply) {
            try {
                var outer=Obj(Json().DeserializeObject(reply));
                var answer=Obj(((object[])outer["choices"]).Single());
                string content=Obj(answer["message"])["content"] as string;
                if((string)answer["finish_reason"]!="stop" || String.IsNullOrWhiteSpace(content))throw new InvalidDataException();
                var body=Obj(Json().DeserializeObject(content));
                if(body.Count!=1)throw new InvalidDataException();
                var rows=(object[])body["records"];
                var used=new HashSet<int>();var result=new List<Draft>();
                Func<object,Role,string> take=(id,role)=>{
                    if(!(id is int) || (int)id<1 || (int)id>parts.Count || !used.Add((int)id))throw new InvalidDataException();
                    var p=parts[(int)id-1];
                    if(p.Label!=Role.none && p.Label!=role)throw new InvalidDataException();
                    return p.Raw;
                };
                foreach(var record in rows) {
                    var fields=Obj(record);
                    if(fields.Count!=3)throw new InvalidDataException();
                    result.Add(new Draft {
                        Note=String.Join(" ",((object[])fields["note"]).Select(id=>take(id,Role.note))),
                        Login=take(fields["login"],Role.login),Secret=take(fields["password"],Role.password)
                    });
                }
                if(used.Count!=parts.Count || result.Count==0)throw new InvalidDataException();
                return result;
            } catch {throw new RuleException("DeepSeek 结果为空或编号不可靠。请改用本地拆分或检查原文。");}
        }
        internal static async Task<List<Draft>> Online(List<Piece> parts,string key,HttpMessageHandler transport=null) {
            if(String.IsNullOrWhiteSpace(key))throw new RuleException("请先设置 DeepSeek API Key。");
            try {
                using(var client=new HttpClient(transport??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=false})) {
                    client.Timeout=TimeSpan.FromSeconds(25);client.MaxResponseContentBufferSize=131072;
                    client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
                    using(var body=new StringContent(Request(parts),Encoding.UTF8,"application/json"))
                    using(var response=await client.PostAsync(Endpoint,body).ConfigureAwait(false)){
                        if(!response.IsSuccessStatusCode)
                            throw new RuleException("DeepSeek 请求未成功（"+(int)response.StatusCode+"）。请检查密钥、额度或网络。");
                        return Parse(parts,await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }
            }catch(RuleException){throw;}
            catch(OperationCanceledException){throw new RuleException("DeepSeek 请求超时，未自动重试。");}
            catch {throw new RuleException("DeepSeek 连接失败，请稍后再试或改用本地拆分。");}
        }
    }
    internal static class ApiKey {
        static readonly string FileName=Path.Combine(Path.GetDirectoryName(Settings.FileName),"deepseek.dpapi");
        static readonly byte[] Purpose=Encoding.UTF8.GetBytes("QiKey.deepseek.v1");
        internal static bool Exists {get{return File.Exists(FileName);}}
        internal static void Remove(){File.Delete(FileName);}
        internal static string Read(){
            if(!Exists)return "";
            var data=ProtectedData.Unprotect(File.ReadAllBytes(FileName),Purpose,DataProtectionScope.CurrentUser);
            try {return Encoding.UTF8.GetString(data);}finally{Array.Clear(data,0,data.Length);}
        }
        internal static void Save(string value) {
            if(!Regex.IsMatch(value,@"\A[A-Za-z0-9._\-]{8,512}\z"))throw new RuleException("请检查 API Key 格式。");
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            var bytes=Encoding.UTF8.GetBytes(value);
            try {
                File.WriteAllBytes(FileName,ProtectedData.Protect(bytes,Purpose,DataProtectionScope.CurrentUser));
            }finally{Array.Clear(bytes,0,bytes.Length);}
        }
    }
}
