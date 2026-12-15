using System;
using System.Threading;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows.Forms;

namespace SmallKey {
    internal static partial class Check {
        delegate bool EnumProc(IntPtr w,IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc fn,IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, EnumProc fn,IntPtr param);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder buf,int n);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder buf,int n);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool PostMessage(IntPtr w,uint msg,IntPtr p,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr w,uint msg,IntPtr p,string l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")] static extern IntPtr Fetch(IntPtr w,uint msg,IntPtr p,StringBuilder l);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h,int index,StringBuilder data,int n,out int size);
        static string root=Directory.GetCurrentDirectory();
        static string app=Path.Combine(root,@"成品\小密.exe");
        static string scratch=Path.Combine(root,".checks",Guid.NewGuid().ToString("N"));
        static string vaultFile=Path.Combine(scratch,@"SmallKey\accounts.sqlite3");
        static int count;
        static void Assert(bool yes,string name) {if(!yes)throw new Exception(name);Console.WriteLine("PASS "+(++count)+" "+name);}
        static string Caption(IntPtr h){
            var b=new StringBuilder(512);Fetch(h,13,(IntPtr)512,b);return b.ToString();
        }
        static string Kind(IntPtr h){
            var b=new StringBuilder(256);GetClassName(h,b,256);return b.ToString();
        }
        static IntPtr Window(int id,string title) {
            IntPtr found=IntPtr.Zero;
            for(int n=0;n<65 && found==IntPtr.Zero;n++){
                EnumWindows((h,l)=>{int pid;GetWindowThreadProcessId(h,out pid);if(pid==id&&IsWindowVisible(h)&&Caption(h)==title)found=h;return true;},IntPtr.Zero);
                if(found==IntPtr.Zero)Thread.Sleep(50);
            }
            if(found==IntPtr.Zero)throw new Exception("Missing test window "+title);
            Thread.Sleep(120);return found;
        }
        static List<IntPtr> Children(IntPtr win){
            var children=new List<IntPtr>();
            EnumChildWindows(win,(h,l)=>{if(IsWindowVisible(h))children.Add(h);return true;},IntPtr.Zero);return children;
        }
        static IntPtr Child(IntPtr win,string caption){
            for(int i=0;i<14;i++){
                var h=Children(win).FirstOrDefault(x=>Caption(x)==caption);
                if(h!=IntPtr.Zero)return h;
                Thread.Sleep(50);
            }
            throw new Exception("Missing UI element "+caption);
        }
        static void Click(IntPtr h){
            PostMessage(h,0x201,(IntPtr)1,(IntPtr)0x0009000B);
            Thread.Sleep(30);
            PostMessage(h,0x202,IntPtr.Zero,(IntPtr)0x0009000B);
            Thread.Sleep(140);
        }
        static void Set(IntPtr h,string text){SendMessage(h,12,IntPtr.Zero,text);}
        static void Save(Process p,IntPtr win,string note,string login,string secret) {
            Click(Child(win,"＋ 新增"));
            IntPtr editor=Window(p.Id,"新增");
            var boxes=Children(editor).Where(h=>Kind(h).Contains(".EDIT.")).ToList();
            Assert(boxes.Count>=3,"editor contains three fields");
            Set(boxes[0],note);Set(boxes[1],login);Set(boxes[2],secret);
            Click(Child(editor,"保存"));
            Assert(Child(win,note)!=IntPtr.Zero,"save in UI");
        }
        static void Close(Process p, IntPtr w){
            PostMessage(w,16,IntPtr.Zero,IntPtr.Zero);
            if(!p.WaitForExit(3000))throw new Exception("test instance did not exit");
        }
        static void Memory(Process p){
            Thread.Sleep(1000);p.Refresh();
            Console.WriteLine("Idle working set={0} bytes, private={1} bytes",p.WorkingSet64,p.PrivateMemorySize64);
        }
        static string note1="蓝色样例",login1="例子+{A}^%7",password1="测!$()[]+^&{Tab}🙂";
        const string adminPassword="虚构 小密+123🙂";
        static void OpenGate(IntPtr w,bool setup,bool inProcess=false){
            var boxes=Children(w).Where(h=>Kind(h).Contains(".EDIT.")).ToList();
            if(boxes.Count!=(setup?2:1))throw new Exception("gate not visible");
            foreach(var box in boxes)Set(box,adminPassword);
            var submit=Child(w,setup?"创建并进入":"解锁");
            if(inProcess)UiClick(submit);else Click(submit);
            Assert(Child(w,"＋ 新增")!=IntPtr.Zero,"administrator gate");
        }
        static Vault OpenStore(){
            var v=new Vault(vaultFile);v.Unlock(adminPassword);return v;
        }
        static void Real(){
            using(var p=Isolation.Start(app,"")){try{
                var w=Window(p.Id,"小密");Memory(p);
                OpenGate(w,true);Save(p,w,note1,login1,password1);
                Save(p,w,"橙色样例","sample-2","sample-two");
                Assert(File.Exists(vaultFile),"sandboxed SQLite file");
                var bytes=File.ReadAllBytes(vaultFile);
                Assert(new[]{note1,login1,password1}.All(x=>Encoding.UTF8.GetString(bytes).Contains(x)) && !Encoding.UTF8.GetString(bytes).Contains(adminPassword),"SQLite plaintext columns and hashed admin");
                Click(Child(w,"更多"));Click(Child(w,"锁定小密"));Assert(Child(w,"解锁")!=IntPtr.Zero && !Children(w).Any(h=>Caption(h)==login1),"locked account card");Close(p,w);}finally{if(!p.HasExited)p.Kill();}
            }
            using(var p=Isolation.Start(app,"")){try{
                var w=Window(p.Id,"小密");
                Memory(p);
                OpenGate(w,false); Memory(p);Click(Child(w,"下一条"));
                Assert(Child(w,login1)!=IntPtr.Zero,"reopen then select by note");
                Click(Child(w,"一起输入"));
                Assert(Children(w).Any(h=>Caption(h).StartsWith("先点目标输入框")),"no foreground blocks input");
                Click(Child(w,"更多"));Click(Child(w,"锁定小密"));Assert(Child(w,"解锁")!=IntPtr.Zero && !Children(w).Any(h=>Caption(h)==login1),"locked account card");Close(p,w);}finally{if(!p.HasExited)p.Kill();}
            }
        }
        [STAThread] static int Main(string[] args) {
            if(args.Length==1 && (args[0]=="fixture"||args[0]=="plain"))return Fixture(args[0]=="fixture");try {return Isolation.Run(args,Run);}catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);return 1;}
        }
        static int Run(){
            var name=new StringBuilder(256);int size;
            GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,name,512,out size);
            Assert(name.ToString().StartsWith("SmallKeyTests"),"separate desktop");
            Directory.CreateDirectory(scratch);
            Environment.SetEnvironmentVariable("LOCALAPPDATA",scratch);
            try {
                Real(); Flows(); Features();Sample();
                Console.WriteLine("TOTAL PASS "+count);return 0;
            }finally{
                foreach(var path in new[]{vaultFile,Path.Combine(scratch,"QiKey","keys.dpapi"),Path.Combine(scratch,"QiKey","deepseek.dpapi")})
                    if(File.Exists(path)) File.Delete(path);
                if(Directory.Exists(Path.GetDirectoryName(vaultFile)))Directory.Delete(Path.GetDirectoryName(vaultFile));
                Directory.Delete(scratch);
            }
        }
    }
}
