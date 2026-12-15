using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SmallKey {
    // Both native front ends create their databases from src/Shared/Assets/Schema.sql.
    internal sealed class Snapshot {
        internal string Salt,Hash,Shortcuts="[]",Key="";
        internal List<Entry> Rows=new List<Entry>();
        internal Snapshot Clone(){
            return new Snapshot{Salt=Salt,Hash=Hash,Shortcuts=Shortcuts,Key=Key,
                Rows=Rows.Select(e=>e.Clone()).ToList()};
        }
        internal bool Same(Snapshot s){
            return Salt==s.Salt && Hash==s.Hash && Shortcuts==s.Shortcuts && Key==s.Key &&
                Rows.Count==s.Rows.Count && Rows.Zip(s.Rows,(x,y)=>x.Same(y)).All(match=>match);
        }
    }
    internal sealed class Database:IDisposable {
        const string SQLite="winsqlite3.dll";
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(IntPtr db,int ms);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_limit(IntPtr db,int id,int value);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr fn,IntPtr arg,IntPtr error);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int len,out IntPtr stmt,IntPtr tail);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_text(IntPtr stmt,int i,byte[] bytes,int len,IntPtr destroy);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text(IntPtr stmt,int i);
        [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_bytes(IntPtr stmt,int i);
        static readonly UTF8Encoding utf=new UTF8Encoding(false,true);
        static byte[] Bytes(string s){return utf.GetBytes(s+"\0");}
        IntPtr db;
        static RuleException Conflict(){return new RuleException("账号库已变化或正在被使用，请重新打开小密。");}
        static void Check(int rc){
            if(rc==5||rc==6)throw Conflict();
            if(rc!=0)throw new RuleException("无法读写 SQLite 账号库，请检查文件与权限。");
        }
        Database(string path){
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            try{
                Check(sqlite3_open_v2(Bytes(Path.GetFullPath(path)),out db,2|0x01000000,IntPtr.Zero));
                Check(sqlite3_busy_timeout(db,600));
                sqlite3_limit(db,0,32*1024*1024);
                Execute("PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY; PRAGMA secure_delete=ON; PRAGMA synchronous=FULL;");
            }catch {Dispose();throw;}
        }
        public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
        void Execute(string sql){Check(sqlite3_exec(db,Bytes(sql),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero));}
        void Run(string sql,Action<string[]> row,params string[] values){
            IntPtr stmt;
            Check(sqlite3_prepare_v2(db,Bytes(sql),-1,out stmt,IntPtr.Zero));
            try {
                for(int i=0;i<values.Length;i++){
                    var data=Bytes(values[i]);
                    Check(sqlite3_bind_text(stmt,i+1,data,data.Length-1,new IntPtr(-1)));
                }
                int rc;
                while((rc=sqlite3_step(stmt))==100){
                    var fields=new string[sqlite3_column_count(stmt)];
                    for(int i=0;i<fields.Length;i++){
                        IntPtr p=sqlite3_column_text(stmt,i);
                        if(p==IntPtr.Zero)throw new InvalidDataException();
                        var bytes=new byte[sqlite3_column_bytes(stmt,i)];
                        Marshal.Copy(p,bytes,0,bytes.Length);
                        if(Array.IndexOf(bytes,(byte)0)>=0)throw new InvalidDataException();
                        fields[i]=utf.GetString(bytes);
                    }
                    row(fields);
                }
                if(rc!=101)Check(rc);
            }finally{sqlite3_finalize(stmt);}
        }
        Snapshot Read(){
            Snapshot value=null;
            Run("SELECT salt,admin_hash,shortcuts,api_key FROM settings WHERE id=1",r=>{
                if(value!=null)throw new InvalidDataException();
                value=new Snapshot{Salt=r[0],Hash=r[1],Shortcuts=r[2],Key=r[3]};
            });
            if(value==null || value.Salt.Length==0 || Convert.FromBase64String(value.Hash).Length!=32)
                throw new InvalidDataException();
            KeyMap.Read(value.Shortcuts);
            Run("SELECT id,title,login,password,category,otp FROM accounts ORDER BY rowid DESC",r=>{
                var e=new Entry{Id=r[0],Title=r[1],Login=r[2],Password=r[3],Category=r[4],
                    Otp=r[5]==""?null:Totp.FromJson(r[5])};
                e.Validate();value.Rows.Add(e);
            });
            if(value.Rows.Select(x=>Guid.ParseExact(x.Id,"D")).Distinct().Count()!=value.Rows.Count)throw new InvalidDataException();
            return value;
        }
        internal static Snapshot Load(string path){
            using(var file=new Database(path)){
                file.Execute("BEGIN");var s=file.Read();file.Execute("COMMIT");return s;
            }
        }
        internal static void Save(string path,Snapshot old,Snapshot next){
            if(old!=null){using(var file=new Database(path))file.Write(old,next);return;}
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
            try{
                using(var file=new Database(temp))file.Write(null,next);
                File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        void Write(Snapshot old,Snapshot next){
            Execute("BEGIN IMMEDIATE");
            try {
                if(old==null){
                    using(var source=new StreamReader(typeof(Database).Assembly.GetManifestResourceStream("Schema.sql")))
                        Execute(source.ReadToEnd());
                }else if(!Read().Same(old))throw Conflict();
                var retained=new HashSet<string>(next.Rows.Select(x=>x.Id));
                var original=(old==null?new List<Entry>():old.Rows).ToDictionary(x=>x.Id);
                foreach(var id in original.Keys.Where(k=>!retained.Contains(k)))Run("DELETE FROM accounts WHERE id=?",null,id);
                foreach(var e in Enumerable.Reverse(next.Rows)){
                    Entry prev;
                    if(original.TryGetValue(e.Id,out prev) && prev.Same(e))continue;
                    e.Validate();
                    Run("INSERT INTO accounts(id,title,login,password,category,otp) VALUES(?,?,?,?,?,?) "+
                        "ON CONFLICT(id) DO UPDATE SET title=excluded.title,login=excluded.login,password=excluded.password,category=excluded.category,otp=excluded.otp",
                        null,e.Id,e.Title,e.Login,e.Password,e.Category,e.OtpJson);
                }
                Run("INSERT OR REPLACE INTO settings(id,salt,admin_hash,shortcuts,api_key) VALUES(1,?,?,?,?)",
                    null,next.Salt,next.Hash,next.Shortcuts,next.Key);
                Execute("COMMIT");
            }catch {try{Execute("ROLLBACK");}catch{}throw;}
        }
    }
}
