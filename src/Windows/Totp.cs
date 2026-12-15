using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
namespace SmallKey {
    internal sealed class Totp {
        public string Seed {get;set;}
        public string Algorithm {get;set;}
        public int Digits {get;set;}
        public int Period {get;set;}
        internal string Label="",Issuer="";
        internal string ToJson(){
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(
                new {seed=Seed,algorithm=Algorithm,digits=Digits,period=Period,issuer=Issuer,label=Label});
        }
        internal static Totp FromJson(string text){
            var fields=new System.Web.Script.Serialization.JavaScriptSerializer{RecursionLimit=4}.Deserialize<Dictionary<string,object>>(text);
            var value=new Totp{Seed=(string)fields["seed"],Algorithm=(string)fields["algorithm"],Digits=(int)fields["digits"],
                Period=(int)fields["period"],Issuer=(string)fields["issuer"],Label=(string)fields["label"]};
            int n=Convert.FromBase64String(value.Seed).Length;
            if(n<10||n>320||!new[]{"SHA1","SHA256","SHA512"}.Contains(value.Algorithm) ||
                (value.Digits!=6&&value.Digits!=8)||value.Period<1||value.Period>86400 ||value.Label==null || value.Issuer==null)throw new InvalidDataException();
            return value;
        }
        internal static long Now {get{return (DateTime.UtcNow.Ticks-621355968000000000L)/10000000;}}
        internal int Remaining(long time){return Period-(int)(time%Period);}
        internal string Code(long time) {
            var key=Convert.FromBase64String(Seed);
            try {
                using(HMAC h=Algorithm=="SHA1"?(HMAC)new HMACSHA1(key):Algorithm=="SHA256"?(HMAC)new HMACSHA256(key):new HMACSHA512(key)){
                    if(Algorithm!="SHA1" && Algorithm!="SHA256" && Algorithm!="SHA512")throw new InvalidDataException();
                    long factor=time/Period;
                    byte[] msg=new byte[8];
                    for(int i=7;i>=0;i--){msg[i]=(byte)factor;factor>>=8;}
                    var digest=h.ComputeHash(msg);
                    int i0=digest.Last()&15;
                    int n=((digest[i0]&127)<<24)|(digest[i0+1]<<16)|(digest[i0+2]<<8)|digest[i0+3];
                    return (n%(Digits==6?1000000:100000000)).ToString(Digits==6?"D6":"D8",System.Globalization.CultureInfo.InvariantCulture);
                }
            }finally{Array.Clear(key,0,key.Length);}
        }
        static byte[] Decode(string input) {
            const string alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            string value=Regex.Replace(input,@"[ \t\r\n\-]","").ToUpperInvariant();
            string core=value.TrimEnd('=');
            if(core.Length<16 || core.Length>512 || !new[]{0,2,4,5,7}.Contains(core.Length%8) ||
               (core.Length!=value.Length && value.Length!=((core.Length+7)/8)*8))throw new FormatException();
            int buffer=0,bits=0;
            var data=new List<byte>();
            foreach(char c in core) {
                int v=alphabet.IndexOf(c);if(v<0)throw new FormatException();
                buffer=(buffer<<5)|v;bits+=5;
                if(bits>=8){bits-=8;data.Add((byte)(buffer>>bits));buffer&=(1<<bits)-1;}
            }
            if(buffer!=0)throw new FormatException();
            return data.ToArray();
        }
        static string Unescape(string value) {
            if(Regex.IsMatch(value,@"%(?![a-fA-F0-9]{2})"))throw new FormatException();
            var decoded=Uri.UnescapeDataString(value.Replace("+"," "));
            if(decoded.Any(Char.IsControl))throw new FormatException();
            return decoded;
        }
        internal static Totp Parse(string text) {
            try {
                string raw=text.Trim();
                if(raw.Length<1 || raw.Length>4096)throw new FormatException();
                var t=new Totp{Algorithm="SHA1",Digits=6,Period=30};
                if(raw.Contains("://")){
                    if(!raw.StartsWith("otpauth://totp/",StringComparison.OrdinalIgnoreCase))
                        throw new RuleException("仅支持标准 TOTP 绑定，不支持 HOTP、迁移码或网页链接。");
                    var match=Regex.Match(raw,@"\Aotpauth://totp/([^/?#]+)\?([^#]+)\z",RegexOptions.IgnoreCase);
                    if(!match.Success)throw new FormatException();
                    string label=Unescape(match.Groups[1].Value);
                    var pair=label.Split(':'); if(pair.Length>2 || pair.Any(String.IsNullOrWhiteSpace))throw new FormatException();
                    t.Label=pair.Last().Trim();if(pair.Length==2)t.Issuer=pair[0].Trim();
                    var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var part in match.Groups[2].Value.Split('&')){
                        int i=part.IndexOf('=');
                        if(i<=0)throw new FormatException();
                        string key=Unescape(part.Substring(0,i)).ToLowerInvariant();
                        if(!new[]{"secret","issuer","algorithm","digits","period"}.Contains(key) || map.ContainsKey(key))
                            throw new RuleException("绑定链接有重复或不支持的参数，请核对。");
                        map.Add(key,Unescape(part.Substring(i+1)));
                    }
                    if(map.ContainsKey("issuer")){
                        if(t.Issuer!=""&&t.Issuer!=map["issuer"])throw new RuleException("绑定链接中的发行方不一致。");
                        t.Issuer=map["issuer"];
                    }
                    if(map.ContainsKey("algorithm"))t.Algorithm=map["algorithm"].ToUpperInvariant();
                    if(!new[]{"SHA1","SHA256","SHA512"}.Contains(t.Algorithm))throw new RuleException("仅支持 SHA1、SHA256、SHA512。");
                    if(map.ContainsKey("digits")){
                        if(!new[]{"6","8"}.Contains(map["digits"]))throw new RuleException("仅支持 6 位或 8 位验证码。");
                        t.Digits=Int32.Parse(map["digits"]);
                    }
                    if(map.ContainsKey("period") && (!Regex.IsMatch(map["period"],@"^[1-9][0-9]{0,4}$") ||
                        !Int32.TryParse(map["period"],out t.PeriodBacking) || t.PeriodBacking>86400))
                        throw new RuleException("验证码周期应在 1 至 86400 秒之间。");
                    if(map.ContainsKey("period"))t.Period=t.PeriodBacking;
                    raw=map["secret"];
                }
                var bytes=Decode(raw);
                try {t.Seed=Convert.ToBase64String(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}
                return t;
            }catch(RuleException){throw;}
            catch{throw new RuleException("请检查 Base32 设置密钥（至少 16 字符）或 TOTP 链接。");}
        }
        int PeriodBacking;
    }
    internal static class Qr {
        internal static void Install() {AppDomain.CurrentDomain.AssemblyResolve+=Resolve;}
        static Assembly zxing;
        static Assembly Resolve(object sender,ResolveEventArgs args) {
            if(new AssemblyName(args.Name).Name!="zxing")return null;
            if(zxing==null)using(var stream=typeof(Qr).Assembly.GetManifestResourceStream("reader.gz"))
            using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
            using(var mem=new MemoryStream()){gzip.CopyTo(mem);zxing=Assembly.Load(mem.ToArray());}
            return zxing;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Totp Read(Bitmap bmp) {
            if(bmp.Width>8192 || bmp.Height>8192 || (long)bmp.Width*bmp.Height>25000000)throw new RuleException("图片过大，请只截取二维码。");
            var reader=new ZXing.BarcodeReader{AutoRotate=true};
            reader.Options.PossibleFormats=new[]{ZXing.BarcodeFormat.QR_CODE};
            reader.Options.TryHarder=true;
            var result=reader.DecodeMultiple(bmp);
            if(result==null || result.Length!=1)throw new RuleException("请只选一个清晰、完整的绑定二维码。");
            if(!result[0].Text.StartsWith("otpauth://totp/",StringComparison.OrdinalIgnoreCase))
                throw new RuleException("二维码不是标准 TOTP 绑定链接。");
            return Totp.Parse(result[0].Text);
        }
    }
}
