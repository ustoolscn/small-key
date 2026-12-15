using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;

namespace QiKey {
    internal sealed class TypeOnce {
        [StructLayout(LayoutKind.Sequential)] struct Gui {
            public uint size,flags;
            public IntPtr active,focus,capture,owner,move,caret;
            public int x,y,r,b;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Keyboard {
            public ushort vk,scan;
            public uint flags,time;
            public UIntPtr extra;
        }
        // x64 INPUT union reserves 32 bytes, beginning at offset 8.
        [StructLayout(LayoutKind.Explicit,Size=40)] internal struct Input {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public Keyboard key;
        }
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out int pid);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref Gui gui);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, Input[] inputs,int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr handle,StringBuilder name,int n);
        [DllImport("kernel32.dll")] static extern int GetCurrentProcessId();
        // Keep OS calls at the boundary so an isolated UI test can use a private desktop.
        internal static Func<IntPtr> Foreground=GetForegroundWindow;
        internal static Func<uint,Input[],int,uint> Dispatch=SendInput;
        const string Hint="请先点一下目标输入框，再点这里的「输入」。";
        const string Lost="窗口或焦点变化，已停止。请核对输入框。";
        readonly IntPtr window;
        readonly uint thread;
        readonly int pid;
        IntPtr focus;
        static bool Shell(IntPtr handle) {
            var name=new StringBuilder(64);
            GetClassName(handle,name,64);
            switch(name.ToString()){
                case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":
                case "CabinetWClass":case "#32768": return true;
                default:return false;
            }
        }
        internal TypeOnce() {
            window=Foreground();
            thread=GetWindowThreadProcessId(window,out pid);
            if(window==IntPtr.Zero || thread==0 || pid==GetCurrentProcessId() || Shell(window)) throw new RuleException(Hint);
            focus=Current();
        }
        IntPtr Current() {
            var gui=new Gui{size=(uint)Marshal.SizeOf(typeof(Gui))};
            int owner;
            if (!GetGUIThreadInfo(thread,ref gui) || gui.active!=window || (gui.flags&30)!=0 ||
                gui.focus==IntPtr.Zero || GetWindowThreadProcessId(gui.focus,out owner)==0 || owner!=pid ||
                Foreground()!=window) throw new RuleException(Lost);
            return gui.focus;
        }
        static Input Key(ushort vk,ushort ch,uint flags) {
            return new Input{type=1,key=new Keyboard{vk=vk,scan=ch,flags=flags}};
        }
        void Send(string text,bool tab) {
            if(!tab && (String.IsNullOrEmpty(text) || text.Length>1024 || Array.Exists(text.ToCharArray(),Char.IsControl)))
                throw new RuleException("内容为空、过长或包含控制字符，已停止。");
            var inputs=new Input[tab?2:text.Length*2];
            try {
                if(tab){ inputs[0]=Key(9,0,0);inputs[1]=Key(9,0,2); }
                else for(int i=0;i<text.Length;i++) {
                    inputs[2*i]=Key(0,text[i],4);inputs[2*i+1]=Key(0,text[i],6);
                }
                foreach(int vk in new[]{16,17,18,91,92})
                    if(GetAsyncKeyState(vk)<0)throw new RuleException("请先松开组合键，再点输入。");
                if(Current()!=focus)throw new RuleException(Lost);
                if(Dispatch((uint)inputs.Length,inputs,40)!=inputs.Length)
                    throw new RuleException("系统拒绝输入。请检查目标权限。");
            } finally {Array.Clear(inputs,0,inputs.Length);}
        }
        void Wait(int ms,bool tab) {
            IntPtr next=focus;
            for(int elapsed=0;elapsed<ms;elapsed+=10) {
                Thread.Sleep(10);
                var now=Current();
                if (now!=next) {
                    if(!tab || next!=focus)throw new RuleException(Lost);
                    next=now;
                }
            }
            focus=next;
        }
        internal void Enter(string login,string password) {
            Wait(40,false);
            if(login!=null) Send(login,false);
            if(login!=null && password!=null) {
                Wait(100,false);
                Send(null,true);
                Wait(190,true);
            }
            if(password!=null) Send(password,false);
        }
    }
}

