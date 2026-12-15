using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Drawing;
namespace SmallKey {
    internal static partial class Check {
        [StructLayout(LayoutKind.Sequential)] struct Gui {
            public uint size,flags;
            public IntPtr active,focus,capture,owner,move,caret;
            public int x,y,r,b;
        }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref Gui gui);
        static int Fixture(bool masked){
            var form=new Form{Text="Preparing test",Width=330,Height=192,StartPosition=FormStartPosition.Manual,Left=16,Top=16};
            var user=new TextBox{Top=14,Left=10,Width=260,TabIndex=0};
            var secret=new TextBox{Top=78,Left=10,Width=260,TabIndex=1,UseSystemPasswordChar=masked};
            form.Controls.AddRange(new Control[]{user,secret});
            form.Shown+=delegate {form.Activate();user.Focus();form.Text="SmallKey Target";};
            Application.Run(form);return 0;
        }
        static int targetId;
        static IntPtr target;
        static IntPtr Focused(){
            int pid;
            var gui=new Gui{size=(uint)Marshal.SizeOf(typeof(Gui))};
            uint thread=GetWindowThreadProcessId(target,out pid);
            if(pid!=targetId || !GetGUIThreadInfo(thread,ref gui) || gui.active!=target || gui.focus==IntPtr.Zero)throw new Exception("test focus");
            return gui.focus;
        }
        static int packets;
        static bool switchAfterTab;
        static bool lose;
        static List<string> steps=new List<string>();
        // An inactive Windows desktop has no system foreground and cannot accept SendInput.
        // Translate the exact packet buffer into messages addressed only to this private fixture.
        public static uint Dispatch(uint size,Array inputs,int bytes){
            packets++;
            if(bytes!=40 || size!=inputs.Length || size%2!=0)throw new Exception("INPUT layout");
            IntPtr h=Focused();
            var block=new StringBuilder();
            for(int i=0;i<size;i++){
                object packet=inputs.GetValue(i);
                var key=packet.GetType().GetField("key").GetValue(packet);
                ushort vk=(ushort)key.GetType().GetField("vk").GetValue(key);
                ushort scan=(ushort)key.GetType().GetField("scan").GetValue(key);
                uint flags=(uint)key.GetType().GetField("flags").GetValue(key);
                if(vk==0 && flags==(i%2==0?4:6)) {
                    if(i%2==0){block.Append((char)scan);PostMessage(h,0x102,(IntPtr)scan,IntPtr.Zero);}
                } else if(vk==9 && flags==(i%2==0?0:2)) {
                    PostMessage(h,i%2==0?0x100u:0x101u,(IntPtr)9,IntPtr.Zero);
                    if(i==0)block.Append('\t');
                    if(switchAfterTab)lose=true;
                } else throw new Exception("unexpected packet");
            }
            steps.Add(block.ToString());
            return size;
        }
        const BindingFlags Fields=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static void SetHook(Type c,string name,object value){c.GetField(name,Fields).SetValue(null,value);}
        static string clipboard;
        static uint sequence;
        static IntPtr clipOwner;
        static void InstallClip(Type t,IntPtr owner){
            clipOwner=owner;
            SetHook(t,"Open",new Func<IntPtr,bool>(_=>true));
            SetHook(t,"Close",new Func<bool>(()=>true));
            SetHook(t,"Owner",new Func<IntPtr>(()=>clipOwner));
            SetHook(t,"Version",new Func<uint>(()=>sequence));
            SetHook(t,"Empty",new Func<bool>(()=>{sequence++;clipboard=null;return true;}));
            SetHook(t,"Write",new Action<uint,string>((format,text)=>{if(format==13){clipboard=text;sequence++;}}));
        }
        static void UiClick(IntPtr handle){
            Click(handle);Application.DoEvents();Thread.Sleep(70);Application.DoEvents();
        }
        static void Out(Form form,string mode,string one,string two,int n,bool loseFocus=false,bool plain=false){
            using(var child=Isolation.Start(Process.GetCurrentProcess().MainModule.FileName,plain?"plain":"fixture")){
                try {
                    targetId=child.Id;target=Window(child.Id,"SmallKey Target");
                    var boxes=Children(target).Where(h=>Kind(h).Contains(".EDIT.")).ToList();
                    IntPtr first=Focused(),second=boxes.Single(x=>x!=first);
                    packets=0;steps.Clear();lose=false;switchAfterTab=loseFocus;

                    UiClick(Child(form.Handle,mode));
                    Thread.Sleep(100);
                    if(packets!=n) Console.WriteLine("packet count="+packets+" focus changed="+(Focused()!=first)+" guard="+Field<Label>(form,"tip").Text);
                    Assert(packets==n && Caption(first)==one && Caption(second)==two, "button to WinForms / "+mode+(loseFocus?" / lost foreground":plain?" / reject plain second field":""));
                    if(mode=="一起输入"&&!loseFocus&&!plain) Assert(steps.SequenceEqual(new[]{login1,"\t",password1}),"Unicode literal / Tab / password / no Enter");
                    Close(child,target);
                } finally {if(!child.HasExited)child.Kill();}
            }
        }
        static void Flows(){
            var asm=Assembly.LoadFrom(app);
            var type=asm.GetType("SmallKey.TypeOnce");
            var dispatch=type.GetField("Dispatch",Fields);
            dispatch.SetValue(null,Delegate.CreateDelegate(dispatch.FieldType,typeof(Check).GetMethod("Dispatch")));
            SetHook(type,"Foreground",new Func<IntPtr>(()=>lose?IntPtr.Zero:target));
            var clip=asm.GetType("SmallKey.Clip");
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var form=(Form)Activator.CreateInstance(asm.GetType("SmallKey.FloatWindow"),true)) {
                form.Show();Application.DoEvents();
                var win=form.Handle;
                InstallClip(clip,win);
                OpenGate(win,false,true);UiClick(Child(win,"下一条"));
                using(var bmp=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));bmp.Save(Path.Combine(root,".checks","window.png"));
                }
                Out(form,"一起输入",login1,password1,3);
                if(Environment.GetEnvironmentVariable("SMALLKEY_TEST_BROWSER")=="1"){
                    var start=new ProcessStartInfo("python.exe","tests/Windows/browser.py"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true};
                    using(var p=Process.Start(start)){
                        var payload=Encoding.UTF8.GetBytes(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(steps));
                        p.StandardInput.BaseStream.Write(payload,0,payload.Length);p.StandardInput.Close();
                        Assert(p.WaitForExit(45000) && p.ExitCode==0,"Chrome replay of captured synthetic packet sequence");
                    }
                }
                Out(form,"输入账号",login1,"",1);
                Out(form,"输入密码",password1,"",1);
                Out(form,"一起输入",login1,"",2,true);
                UiClick(Child(win,login1));
                Assert(clipboard==login1,"copy selected account from card");
                var copy=clip.GetMethod("Copy",Fields);var clear=clip.GetMethod("Clear",Fields);
                copy.Invoke(null,new object[]{win,password1,true});
                Assert(clipboard==password1,"copy selected password");
                clear.Invoke(null,new object[]{win});Assert(clipboard==null,"clear unchanged copy");
                copy.Invoke(null,new object[]{win,password1,true});
                clipboard="different";sequence++;clear.Invoke(null,new object[]{win});
                Assert(clipboard=="different","preserve replacement clipboard");
                form.Close();
            }
        }
    }
}


