using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SmallKey {
    internal static class Settings {
        internal static readonly string LocalRoot=Environment.GetEnvironmentVariable("LOCALAPPDATA") ??
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal static readonly string FileName=Path.Combine(LocalRoot,"SmallKey","accounts.sqlite3");
        internal static readonly string LegacyDirectory=Path.Combine(LocalRoot,"QiKey");
    }
    internal sealed class RuleException:Exception {
        public RuleException(string message):base(message){}
    }
    internal sealed class Entry {
        internal string Id=Guid.NewGuid().ToString("D").ToUpperInvariant(),Title="",Login="",Password="",Category="";
        internal Totp Otp;
        internal string Name {get{return Title.Length==0?Login:Title;}}
        internal string OtpJson {get{return Otp==null?"":Otp.ToJson();}}
        internal Entry Clone(){return (Entry)MemberwiseClone();}
        internal bool Same(Entry e){
            return Id==e.Id && Title==e.Title && Login==e.Login && Password==e.Password && Category==e.Category && OtpJson==e.OtpJson;
        }
        internal void Validate(){
            if((Title+Login+Password).Any(Char.IsControl)||Title.Length>200 || Login.Length>512 || Password.Length>1024)
                throw new ArgumentException("请使用单行内容。备注最多 200 字，账号 512 字，密码 1024 字。");
            if(Category.Length>40 || Category.Any(Char.IsControl) || Category=="全部分类")
                throw new ArgumentException("分类最多 40 字，不能叫「全部分类」。");
            if(Otp==null && (String.IsNullOrWhiteSpace(Login)||Password.Length==0))
                throw new ArgumentException("请填写账号和密码，或绑定验证器。");
            if(Otp!=null && String.IsNullOrWhiteSpace(Title) && String.IsNullOrWhiteSpace(Login))
                throw new ArgumentException("请为验证器填写备注或账号。");
        }
    }
    internal sealed class Vault {
        readonly string path;
        Snapshot state;
        internal Vault(string file){path=file;}
        internal bool NeedsSetup {get{return !File.Exists(path);}}
        internal bool Unlocked {get{return state!=null;}}
        // Match the existing Mac verifier byte-for-byte, including UTF-8 and the literal salt string.
        [DllImport("bcrypt.dll",CharSet=CharSet.Unicode)]static extern int BCryptOpenAlgorithmProvider(out IntPtr h,string name,string provider,uint flags);
        [DllImport("bcrypt.dll")]static extern int BCryptCloseAlgorithmProvider(IntPtr h,uint flags);
        [DllImport("bcrypt.dll")]static extern int BCryptDeriveKeyPBKDF2(IntPtr h,byte[] secret,uint sl,byte[] salt,uint saltlen,ulong count,byte[] output,uint n,uint flags);
        static byte[] AdminHash(string password,string salt){
            if(String.IsNullOrWhiteSpace(password))throw new RuleException("请输入管理员密码。");
            var data=Encoding.UTF8.GetBytes(password);var seed=Encoding.UTF8.GetBytes(salt);
            IntPtr h=IntPtr.Zero;var result=new byte[32];
            try{
                if(BCryptOpenAlgorithmProvider(out h,"SHA256",null,8)!=0 ||
                    BCryptDeriveKeyPBKDF2(h,data,(uint)data.Length,seed,(uint)seed.Length,600000,result,32,0)!=0)
                    throw new RuleException("无法校验管理员密码。");
                return result;
            }finally{if(h!=IntPtr.Zero)BCryptCloseAlgorithmProvider(h,0);Array.Clear(data,0,data.Length);}
        }
        internal void Create(string password,bool import=false){
            if(!NeedsSetup)throw new RuleException("账号库已存在，请重新打开小密。");
            var next=new Snapshot{Salt=Guid.NewGuid().ToString("D").ToUpperInvariant()};
            next.Hash=Convert.ToBase64String(AdminHash(password,next.Salt));
            if(import)Legacy.Import(Settings.LegacyDirectory,next);
            Database.Save(path,null,next);state=next;
        }
        internal void Unlock(string password){
            Lock();
            var saved=Database.Load(path);var a=AdminHash(password,saved.Salt);
            var b=Convert.FromBase64String(saved.Hash);int mismatch=0;
            for(int i=0;i<a.Length;i++)mismatch|=a[i]^b[i];
            if(mismatch!=0)throw new RuleException("管理员密码不正确。");
            state=saved;
        }
        internal void Lock(){state=null;}
        Snapshot Current {get{if(!Unlocked)throw new RuleException("请先解锁小密。");return state;}}
        internal List<Entry> List(){return Current.Rows.Select(r=>r.Clone()).ToList();}
        internal string ReadPassword(string id){return Current.Rows.Single(e=>e.Id==id).Password;}
        internal string Key {get{return Current.Key;}set{Commit(s=>s.Key=value);}}
        internal Keys[] Shortcuts {get{return KeyMap.Read(Current.Shortcuts);}set{Commit(s=>s.Shortcuts=KeyMap.Write(value,s.Shortcuts));}}
        internal void ImportLegacy(){Commit(s=>Legacy.Import(Settings.LegacyDirectory,s));}
        void Commit(Action<Snapshot> edit){
            var next=Current.Clone();edit(next);Database.Save(path,state,next);state=next;
        }
        static Entry AddTo(List<Entry> rows,string id,string title,string login,string password,string category,Totp otp){
            var item=id==null?new Entry():rows.Single(e=>e.Id==id);
            item.Title=title.Trim();item.Login=login.Trim();item.Category=(category??"").Trim();
            if(item.Category=="未分类")item.Category="";
            item.Otp=otp;
            if(password.Length!=0)item.Password=password;
            item.Validate();if(id==null)rows.Insert(0,item);return item;
        }
        internal string Save(string id,string title,string login,string password,string category,Totp otp=null){
            string saved=null;Commit(s=>saved=AddTo(s.Rows,id,title,login,password,category,otp).Id);return saved;
        }
        internal string Batch(List<Draft> drafts,string category){
            if(drafts.Count==0)throw new ArgumentException("请先整理并核对内容。");
            string first=null;
            Commit(s=>{foreach(var d in Enumerable.Reverse(drafts))first=AddTo(s.Rows,null,d.Note,d.Login,d.Secret,category,null).Id;});
            return first;
        }
        internal void Delete(string id){Commit(s=>s.Rows.Remove(s.Rows.Single(e=>e.Id==id)));}
    }

    // Read-only migration, invoked only after a person chooses to import the previous Windows vault.
    internal static class Legacy {
        internal static bool Exists {get{return File.Exists(Path.Combine(Settings.LegacyDirectory,"vault.v1.bin"));}}
        sealed class Row {
            public string Id{get;set;}public string Title{get;set;}public string Login{get;set;}
            public string Category{get;set;}public string Encrypted{get;set;}public Totp Otp{get;set;}
        }
        static byte[] Decrypt(byte[] input,string purpose){
            return ProtectedData.Unprotect(input,purpose==null?null:Encoding.UTF8.GetBytes(purpose),DataProtectionScope.CurrentUser);
        }
        internal static void Import(string directory,Snapshot next){
            var data=Decrypt(File.ReadAllBytes(Path.Combine(directory,"vault.v1.bin")),"QiKey.v1.envelope");
            var rows=new JavaScriptSerializer{MaxJsonLength=8388608}.Deserialize<List<Row>>(Encoding.UTF8.GetString(data));
            var ids=new HashSet<Guid>(next.Rows.Select(e=>Guid.Parse(e.Id)));
            foreach(var r in Enumerable.Reverse(rows)){
                var id=Guid.Parse(r.Id);if(!ids.Add(id))continue;
                var entry=new Entry{Id=id.ToString("D").ToUpperInvariant(),Title=r.Title??"",Login=r.Login??"",Category=r.Category??"",Otp=r.Otp};
                if(!String.IsNullOrEmpty(r.Encrypted))entry.Password=Encoding.UTF8.GetString(Decrypt(Convert.FromBase64String(r.Encrypted),r.Id));
                entry.Validate();next.Rows.Insert(0,entry);
            }
            string api=Path.Combine(directory,"deepseek.dpapi"),keys=Path.Combine(directory,"keys.dpapi");
            if(next.Key=="" && File.Exists(api))next.Key=Encoding.UTF8.GetString(Decrypt(File.ReadAllBytes(api),"QiKey.deepseek.v1"));
            if(next.Shortcuts=="[]" && File.Exists(keys)){
                var bytes=Decrypt(File.ReadAllBytes(keys),null);
                if(bytes.Length!=20)throw new InvalidDataException();
                next.Shortcuts=KeyMap.Write(Enumerable.Range(0,5).Select(i=>(Keys)BitConverter.ToInt32(bytes,i*4)).ToArray(),"[]");
            }
        }
    }
}
