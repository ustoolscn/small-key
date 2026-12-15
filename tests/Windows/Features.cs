using System;
using System.IO;using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
namespace SmallKey {
    internal static partial class Check {
        static string Enc(byte[] data){
            string abc="ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            int value=0,bits=0;var s=new StringBuilder();
            foreach(byte b in data){
                value=(value<<8)|b;bits+=8;
                while(bits>=5){bits-=5;s.Append(abc[(value>>bits)&31]);}
            }
            if(bits>0)s.Append(abc[(value<<(5-bits))&31]);return s.ToString();
        }
        static bool Reject(Action fn) {try{fn();return false;}catch(RuleException){return true;}}
        static string UriFor(int len,string alg){
            return "otpauth://totp/TEST:fixture%40example.invalid?issuer=TEST&digits=8&algorithm="+alg+"&period=30&secret="+
                Enc(Encoding.ASCII.GetBytes(String.Concat(Enumerable.Repeat("1234567890",7)).Substring(0,len)));
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Synthetic(string uri) {
            var writer=new ZXing.BarcodeWriter{Format=ZXing.BarcodeFormat.QR_CODE};
            writer.Options.Width=420;writer.Options.Height=420;writer.Options.Margin=4;
            using(var img=writer.Write(uri)) {
                using(var stream=new MemoryStream()){
                    img.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
                    stream.Position=0;
                    using(var png=new Bitmap(stream))Assert(Qr.Read(png).Code(59)=="94287082","synthetic QR / PNG / embedded ZXing decode");
                }
            }
            using(var img=writer.Write("https://example.invalid"))Assert(Reject(()=>Qr.Read(img)),"non TOTP QR rejected");
        }
        static void OtpTests(){
            long[] times={59,1111111109,1111111111,1234567890,2000000000,20000000000};
            var expected=new[]{"94287082 07081804 14050471 89005924 69279037 65353130","46119246 68084774 67062674 91819424 90698825 77737706","90693936 25091201 99943326 93441116 38618901 47863826"};
            var links=new[]{UriFor(20,"SHA1"),UriFor(32,"SHA256"),UriFor(64,"SHA512")};
            for(int i=0;i<3;i++){
                var otp=Totp.Parse(links[i]);
                Assert(String.Join(" ",times.Select(t=>otp.Code(t)))==expected[i],"RFC 6238 six vectors / "+otp.Algorithm);
            }
            string seed=links[0].Split('=').Last();
            var manual=Totp.Parse(seed.ToLowerInvariant());
            Assert(manual.Digits==6 && manual.Period==30 && manual.Code(59)=="287082" && manual.Remaining(59)==1 &&
                manual.Remaining(60)==30 && manual.Code(59)!=manual.Code(60),"Base32 / time boundary");
            var alt=Totp.Parse(links[0].Replace("period=30","period=45"));
            Assert(alt.Remaining(89)==1 && alt.Code(89)=="94287082","custom period");
            Assert(new[]{"abcd","otpauth://hotp/x?secret="+seed,"otpauth://totp/x?secret=019_","https://example.invalid",
                links[0].Replace("digits=8","digits=7"),links[0].Replace("SHA1","md5"),links[0]+"&period=0",
                links[0].Replace("period=30","period=0"),links[0].Replace("issuer=TEST","issuer=other")
            }.All(s=>Reject(()=>Totp.Parse(s))),"reject 9 malformed inputs / HOTP");
            Synthetic(links[0]);
            var v=OpenStore();
            string id=v.Save(null,"独立验证器","","","验证",manual);
            var stored=OpenStore().List().Single(x=>x.Id==id);
            string raw=Encoding.UTF8.GetString(File.ReadAllBytes(vaultFile));
            Assert(stored.Otp.Code(59)=="287082" && String.IsNullOrEmpty(stored.Password) && !raw.Contains(seed) && raw.Contains(manual.Seed),"SQLite authenticator-only reopen");
            v.Save(id,"已绑定","abc","fixture","测试",alt);
            v.Save(id,"已解绑","abc","","测试",null);
            Assert(v.List().Single(x=>x.Id==id).Otp==null && v.ReadPassword(id)=="fixture","remove binding preserves password");
            v.Delete(id);
        }
        sealed class Mock: HttpMessageHandler {
            internal string Mode,Payload;
            internal bool Protocol;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) {
                Payload=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                Protocol=req.RequestUri.AbsoluteUri=="https://api.deepseek.com/chat/completions" && req.Method==HttpMethod.Post &&
                    req.Headers.Authorization.Scheme=="Bearer" && req.Headers.Authorization.Parameter=="synthetic-key" &&
                    Payload.Contains("\"model\":\"deepseek-flash\"") && Payload.Contains("\"type\":\"disabled\"") &&
                    Payload.Contains("\"type\":\"json_object\"");
                if(Mode=="timeout")throw new TaskCanceledException();
                if(Mode=="denied")return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                string data="{\"records\":[{\"note\":[3],\"login\":2,\"password\":1},{\"note\":[4],\"login\":6,\"password\":5}]}";
                if(Mode=="blank")data=" ";
                if(Mode=="bad")data="not json";
                if(Mode=="dup")data=data.Replace("[3]","[4]");
                if(Mode=="range")data=data.Replace("[4]","[17]");
                if(Mode=="invented")data=data.Replace("[3]","[\"arbitrary\"]");
                if(Mode=="swap")data=data.Replace("\"login\":2,\"password\":1","\"login\":1,\"password\":2");
                var json=new JavaScriptSerializer().Serialize(new{choices=new[]{new{finish_reason=Mode=="short"?"length":"stop",message=new{content=data}}}});
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)};
            }
        }
        static void OrganizeTests(){
            var fragments=Organizer.Split("密码：T^/&!+{v},X@4，账号：qa01@example.invalid，备注：虚构研发组\n备注=虚构财务组 密码=Kz={x}[]_()7! 账号=user09");
            var local=Organizer.Local(fragments);
            Assert(fragments.Count==6 && local.Count==2 && local[0].Secret=="T^/&!+{v},X@4" && local[1].Login=="user09" &&
                local[1].Secret=="Kz={x}[]_()7!","offline / multiple arbitrary order / punctuation and case");
            var mixed=Organizer.Local(Organizer.Split("仓库 qa12@example.invalid XX^!{}a\nabc@example.invalid 客服 P+%!?a"));
            Assert(mixed.Count==2 && mixed[1].Note=="客服" && mixed[0].Login=="qa12@example.invalid","unlabeled mixed text");
            var fake=new Mock();
            var response=Organizer.Online(fragments,"synthetic-key",fake).GetAwaiter().GetResult();
            Assert(fake.Protocol && response.Count==2 && response[0].Secret==local[0].Secret && response[1].Note==local[1].Note,"DeepSeek contract and local reconstruction");
            Assert(fragments.All(p=>!fake.Payload.Contains(p.Raw)) && !fake.Payload.Contains("synthetic-key") &&
                !Organizer.Request(Organizer.Split("unlabeled-secret-888 無法識別原始文本")).Contains("unlabeled-secret-888"),"no input or key in request body");
            Assert(new[]{"timeout","denied","blank","bad","dup","range","invented","swap","short"}.All(mode=>
                Reject(()=>Organizer.Online(fragments,"synthetic-key",new Mock{Mode=mode}).GetAwaiter().GetResult())),"nine remote rejection scenarios");
            var v=OpenStore();
            v.Key="synthetic-key";Assert(OpenStore().Key=="synthetic-key","API key round trip");
            v.Key="";Assert(OpenStore().Key=="","remove stored API key");
            var saved=v.Batch(response,"批量演示");
            Assert(v.List().Count(x=>x.Category=="批量演示")==2 && v.ReadPassword(saved)==local[0].Secret,"save batch with category");
            var file=File.ReadAllBytes(vaultFile);
            try{v.Batch(new List<Draft>{new Draft(),local[0]},"bad");}catch(ArgumentException){}
            Assert(file.SequenceEqual(File.ReadAllBytes(vaultFile)),"invalid batch leaves vault unchanged");
        }
        static T Field<T>(object form,string key){return (T)form.GetType().GetField(key,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);}
        static object Invoke(object form,string key,params object[] args){
            return form.GetType().GetMethod(key,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,args);
        }
        static void Snapshot(Form f,string filename){
            Application.DoEvents();
            using(var bmp=new Bitmap(f.Width,f.Height)){
                f.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
                bmp.Save(Path.Combine(root,".checks",filename+".png"));
            }
        }
        static void PumpFor(int ms){
            var t=Stopwatch.StartNew();while(t.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(10);}
        }
        static void Sample(){
            string demo=Path.Combine(scratch,"showcase.bin");
            var v=new Vault(demo);v.Create(adminPassword);
            v.Save(null,"差旅预订","traveler@example.invalid","example-4","生活");
            v.Save(null,"个人网盘","cloud@example.invalid","example-3","生活");
            v.Save(null,"团队邮箱","studio@example.invalid","example-2","工作",Totp.Parse(UriFor(20,"SHA1").Replace("digits=8","digits=6")));
            v.Save(null,"设计工作台","design@example.invalid","example-1","工作");
            File.Copy(demo,vaultFile,true);File.Delete(demo);
            var asm=Assembly.LoadFrom(app);
            using(var form=(Form)Activator.CreateInstance(asm.GetType("SmallKey.FloatWindow"),true)){
                form.Show();Application.DoEvents();
                Snapshot(form,"gate");OpenGate(form.Handle,false,true);UiClick(Child(form.Handle,"下一条"));
                Snapshot(form,"preview");UiClick(Child(form.Handle,"查找"));Snapshot(form,"list");form.Close();
            }
        }
        static void Compatibility(){
            Directory.CreateDirectory(Settings.LegacyDirectory);var path=Path.Combine(Settings.LegacyDirectory,"vault.v1.bin");
            var oldId=Guid.NewGuid().ToString("N");
            var utf=Encoding.UTF8;
            Func<string,string,byte[]> seal=(plain,purpose)=>ProtectedData.Protect(utf.GetBytes(plain),utf.GetBytes(purpose),DataProtectionScope.CurrentUser);
            var json=new JavaScriptSerializer().Serialize(new[]{new {
                Id=oldId,Title="旧版样例",Login="legacy-demo",Encrypted=Convert.ToBase64String(seal("dummy-only",oldId)),
                Type="web",Target="https://legacy.invalid",Hash="",Selected=true
            }});
            try {
                File.WriteAllBytes(path,seal(json,"QiKey.v1.envelope"));var saved=File.ReadAllBytes(path);
                var temp=Path.Combine(scratch,"import.sqlite3");
                var v=new Vault(temp);v.Create(adminPassword,true);v.ImportLegacy();
                var id=v.List().Single().Id;
                Assert(Guid.Parse(id)==Guid.Parse(oldId) && v.ReadPassword(id)=="dummy-only" && File.ReadAllBytes(path).SequenceEqual(saved),"read-only DPAPI import / duplicate protection");
                var concurrent=new Vault(temp);concurrent.Unlock(adminPassword);
                v.Save(id,"重新命名","legacy-demo","","已迁移");
                Assert(v.List().Single().Category=="已迁移" && v.ReadPassword(id)=="dummy-only","edit keeps imported secret");
                Assert(Reject(()=>concurrent.Delete(id)),"stale writer blocked");
                Assert(Reject(()=>v.Unlock("incorrect")) && !v.Unlocked,"wrong password locks");
                v.Unlock(adminPassword);v.Lock();Assert(Reject(()=>v.List()),"locked store blocks reads");
                File.WriteAllBytes(temp,new byte[]{1,2,3,4});
                Assert(Reject(()=>v.Unlock(adminPassword)) && File.ReadAllBytes(temp).Length==4,"corrupt SQLite not overwritten");
                File.Delete(temp);
            } finally {if(File.Exists(path))File.Delete(path);Directory.Delete(Settings.LegacyDirectory);}
        }
        [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] static extern int sqlite3_open(byte[] p,out IntPtr db);
        [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr cb,IntPtr ctx,IntPtr err);
        [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] static extern int sqlite3_close(IntPtr db);
        static void Exchange(){
            var name=Path.Combine(scratch,"shared.sqlite3");
            var sql=File.ReadAllText(Path.Combine(root,"src/Shared/Assets/Schema.sql"))+"\n"+File.ReadAllText(Path.Combine(root,"tests/shared.sql"));
            IntPtr db;
            if(sqlite3_open(Encoding.UTF8.GetBytes(name+"\0"),out db)!=0)throw new Exception("fixture database");
            try{
                Assert(sqlite3_exec(db,Encoding.UTF8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)==0,"shared SQL fixture");
            } finally {sqlite3_close(db);}
            try{
                var store=new Vault(name);store.Unlock("Example 小密 2026");
                var e=store.List().Single();
                Assert(e.Otp.Code(59)=="94287082" && e.Password==" test+{Tab}🙂 " && e.Category=="示例","shared administrator hash, OTP JSON and Unicode");
                var keys=store.Shortcuts;
                Assert(keys[3]==(Keys.Control|Keys.Shift|Keys.B) && keys[0]==Keys.None,"Carbon key translation");
                keys[1]=Keys.Control|Keys.Alt|Keys.D9;
                store.Shortcuts=keys;
                store.Save(e.Id,"改名",e.Login,"",e.Category,e.Otp);
                store.Lock();store.Unlock("Example 小密 2026");
                Assert(store.List().Single().Password==e.Password && store.Shortcuts[1]==keys[1] &&
                    Database.Load(name).Shortcuts.Contains("toggle"),"shared round trip retains Command-only shortcut");
            }finally{File.Delete(name);}
        }
        static void Features(){
            Assert(Settings.FileName==vaultFile,"tests use scratch path only");
            Qr.Install();Exchange();Compatibility();OtpTests();OrganizeTests();
            var v=OpenStore();
            var blue=v.List().Single(x=>x.Title==note1);
            v.Save(blue.Id,blue.Title,blue.Login,"","个人");
            Assert(OpenStore().List().Single(x=>x.Id==blue.Id).Category=="个人","move category persists");
            var map=new[]{Keys.F6,Keys.F7,Keys.F8,Keys.F9,Keys.F10}.Select(x=>x|Keys.Shift|Keys.Alt|Keys.Control).ToArray();
            using(var f=new FloatWindow()) {
                f.Show();Application.DoEvents();OpenGate(f.Handle,false,true);
                InstallClip(typeof(Clip),f.Handle);
                var folders=Field<ComboBox>(f,"folders");var search=Field<TextBox>(f,"search");
                var rows=Field<ListBox>(f,"rows");UiClick(Child(f.Handle,"查找"));
                folders.SelectedItem="未分类";Assert(Field<Entry>(f,"choice").Login=="sample-2","uncategorized");
                folders.SelectedItem="批量演示";search.Text="QA01";
                Assert(rows.Items.Count==1 && Field<Entry>(f,"choice").Login=="qa01@example.invalid","category + case-insensitive login search");
                search.Text="Kz={x}";
                Assert(Field<Entry>(f,"choice")==null && new[]{"go","one","two"}.All(x=>!Field<CardHit>(f,x).Enabled),"password excluded / empty result disables all three");
                search.Clear();Assert(rows.Items.Count==2,"clear search");
                folders.SelectedIndex=0;search.Text="蓝色";UiClick(Child(f.Handle,"查找"));
                TypeOnce.Foreground=()=>lose?IntPtr.Zero:target;TypeOnce.Dispatch=(n,buffer,len)=>Dispatch(n,buffer,len);
                Assert(Field<Entry>(f,"choice").Id==blue.Id,"search selects visible note");
                Out(f,"一起输入",login1,password1,3);
                Out(f,"输入账号",login1,"",1);Out(f,"输入密码",password1,"",1);
                Out(f,"一起输入",login1,"",2,false,true);
                Assert(Invoke(f,"ApplyKeys",new object[]{map})==null,"register 5 hotkeys");
                var dup=(Keys[])map.Clone();dup[1]=dup[0];
                Assert(Invoke(f,"ApplyKeys",new object[]{dup})!=null && !ShortcutDialog.Suitable(Keys.A),"duplicate and bare key rejected");
                f.Close();
            }
            using(var f=new FloatWindow()){
                f.Show();Application.DoEvents();OpenGate(f.Handle,false,true);InstallClip(typeof(Clip),f.Handle);
                Assert(Field<Keys[]>(f,"shortcuts").SequenceEqual(map) && Field<bool[]>(f,"registered").All(b=>b),"restart re-registers keys");
                using(var other=new FloatWindow()){
                    other.Show();Application.DoEvents();OpenGate(other.Handle,false,true);
                    Assert(Invoke(other,"ApplyKeys",new object[]{map})!=null,"occupied shortcut rejected");
                    other.Close();
                }
                var search=Field<TextBox>(f,"search");search.Text="蓝色";
                foreach(int which in new[]{1,2,3}) {
                    using(var child=Isolation.Start(Process.GetCurrentProcess().MainModule.FileName,"fixture")){
                        try {
                            targetId=child.Id;target=Window(child.Id,"SmallKey Target");lose=false;switchAfterTab=false;steps.Clear();
                            PostMessage(f.Handle,0x312,(IntPtr)(0x57A0+which),IntPtr.Zero);
                            PumpFor(750); if(steps.Count!=(which==3?3:1))Console.WriteLine("Synthetic strokes count: "+steps.Count+"  guard: "+Field<Label>(f,"tip").Text);
                            Assert(steps.SequenceEqual(which==1?new[]{login1}:which==2?new[]{password1}:new[]{login1,"\t",password1}),"WM_HOTKEY dispatch "+which);
                            Close(child,target);
                        }finally{if(!child.HasExited)child.Kill();}
                    }
                }
                search.Text="absent";steps.Clear();Invoke(f,"Shortcut",0x57A1);PumpFor(100);
                Assert(steps.Count==0,"hidden selection cannot send");
                Invoke(f,"Shortcut",0x57A0);PumpFor(100);
                Assert(f.WindowState==FormWindowState.Minimized,"minimize shortcut");Invoke(f,"Shortcut",0x57A0);PumpFor(100);
                Assert(f.WindowState==FormWindowState.Normal,"restore shortcut");
                v=Field<Vault>(f,"vault");string id=v.Save(null,"验证器演示","","","",Totp.Parse(UriFor(20,"SHA1")));
                Invoke(f,"Reload",id);Invoke(f,"Shortcut",0x57A4);PumpFor(150);
                Assert(clipboard!=null && clipboard.Length==8 && !Field<CardHit>(f,"go").Enabled,"copy OTP shortcut / no password action");
                v.Delete(id);Assert(Invoke(f,"ApplyKeys",new object[]{new Keys[5]})==null && OpenStore().Shortcuts.All(x=>x==Keys.None),"clear and unregister");
                f.Close();
            }
            v=OpenStore();
            using(var d=new OrganizeDialog(v,new string[0],"")){
                d.Show();Application.DoEvents();
                Field<TextBox>(d,"input").Text="演示 demo@example.invalid Placeholder+1\n备用 sample02 demo!02";UiClick(Child(d.Handle,"本地拆分"));
                Assert(Field<DataGridView>(d,"grid").Rows.Count==2,"offline editable preview in UI");
                Snapshot(d,"organize");d.Close();
            }
            using(var d=new BindDialog(null)){
                d.Show();Application.DoEvents();Field<TextBox>(d,"text").Text=UriFor(20,"SHA1");
                UiClick(Child(d.Handle,"解析"));
                Assert(d.Result!=null && d.Result.Code(59)=="94287082","paste binding preview in UI");d.Close();
            }
            using(var d=new EditDialog(v,null,new string[0],"")){d.Show();Snapshot(d,"edit");d.Close();}
        }
    }
}

