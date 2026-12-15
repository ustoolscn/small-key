using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;


using System.Web.Script.Serialization;

namespace QiKey {
    internal static class Settings {
        internal static readonly string FileName = Path.Combine(
            Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "QiKey", "vault.v1.bin");
    }
    internal sealed class RuleException : Exception {
        public RuleException(string message) : base(message) {}
    }
    internal sealed class Entry {
        public string Id {get;set;}
        public string Title {get;set;}
        public string Login {get;set;}
        public string Encrypted {get;set;}
        public Totp Otp {get;set;}
        public string Category {get;set;}
        public string Type {get;set;}
        public string Target {get;set;}
        public string Hash {get;set;}
        public bool Selected {get;set;}
    }
    internal sealed class Vault {
        readonly string path;
        static readonly byte[] Scope = Encoding.UTF8.GetBytes("QiKey.v1.envelope");
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        public Vault(string file) { path = file; }
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength=8388608, RecursionLimit=8 }; }
        static byte[] Protect(string plain, byte[] purpose) {
            byte[] bytes = Utf8.GetBytes(plain);
            try { return ProtectedData.Protect(bytes, purpose, DataProtectionScope.CurrentUser); }
            finally { Array.Clear(bytes,0,bytes.Length); }
        }
        static string Unprotect(byte[] cipher, byte[] purpose) {
            byte[] bytes = ProtectedData.Unprotect(cipher, purpose, DataProtectionScope.CurrentUser);
            try { return Utf8.GetString(bytes); }
            finally { Array.Clear(bytes,0,bytes.Length); }
        }
        internal List<Entry> List() {
            byte[] cipher;
            try { cipher = File.ReadAllBytes(path); }
            catch (FileNotFoundException) { return new List<Entry>(); }
            catch (DirectoryNotFoundException) { return new List<Entry>(); }
            var rows = Json().Deserialize<List<Entry>>(Unprotect(cipher, Scope));
            if (rows == null || rows.Any(e => e==null || String.IsNullOrEmpty(e.Id) || (String.IsNullOrEmpty(e.Encrypted) && e.Otp==null)
                || (String.IsNullOrEmpty(e.Login) && e.Otp==null)))
                throw new InvalidDataException();
            return rows;
        }
        // Only ciphertext is written, including the atomic replacement file.
        void Commit(List<Entry> entries) {
            byte[] cipher = Protect(Json().Serialize(entries),Scope);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using (var fs = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    fs.Write(cipher,0,cipher.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal string ReadPassword(string id) {
            Entry item=List().Single(e=>e.Id==id);
            return Unprotect(Convert.FromBase64String(item.Encrypted),Utf8.GetBytes(item.Id));
        }
        static string AddTo(List<Entry> rows,string id,string title,string login,string secret,string category,Totp otp=null) {
            title=title.Trim(); login=login.Trim();
            
            if((title+login+secret).Any(Char.IsControl) || title.Length>200 || login.Length>512 || secret.Length>1024)
                throw new ArgumentException("请使用单行内容。备注最多 200 字，账号 512 字，密码 1024 字。");
            var item=id==null?new Entry{Id=Guid.NewGuid().ToString("N")}:rows.Single(e=>e.Id==id);
            if(otp==null && (login.Length==0 || (String.IsNullOrEmpty(item.Encrypted) && secret.Length==0)))
                throw new ArgumentException("请填写账号和密码，或绑定验证器。");
            if(otp!=null && title=="" && login=="")throw new ArgumentException("请为验证器填写备注或账号。");
            if(id==null) rows.Insert(0,item);
            item.Otp=otp;
            category=(category??"").Trim();
            if(category.Length>40 || category.Any(Char.IsControl) || category=="全部分类")throw new ArgumentException("分类最多 40 字，不能叫「全部分类」。");
            item.Category=category=="未分类"?"":category;
            item.Title=title; item.Login=login; item.Type="manual";item.Selected=false;
            if(secret.Length>0) item.Encrypted=Convert.ToBase64String(Protect(secret,Utf8.GetBytes(item.Id)));
            return item.Id;
        }
        internal string Save(string id,string title,string login,string secret,string category,Totp otp=null) {
            var rows=List();string key=AddTo(rows,id,title,login,secret,category,otp);
            Commit(rows);return key;
        }
        internal string Batch(List<Draft> drafts,string category) {
            if(drafts.Count==0)throw new ArgumentException("请先整理并核对内容。");
            var rows=List();string first=null;
            foreach(var d in Enumerable.Reverse(drafts))
                first=AddTo(rows,null,d.Note,d.Login,d.Secret,category);
            Commit(rows);return first;
        }
        internal void Delete(string id) {
            var rows=List(); rows.Remove(rows.Single(e=>e.Id==id)); Commit(rows);
        }
    }
}

