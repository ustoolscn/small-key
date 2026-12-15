using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace SmallKey {
    static class Isolation {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Startup {
            public int size;
            public string reserved,desktop,title;
            public int x,y,w,h,charsX,charsY,color,flags;
            public short show,reserve;
            public IntPtr buffer,input,output,error;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Info {public IntPtr process, thread;public int pid,tid;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr CreateDesktop(string desktop,IntPtr device,IntPtr mode,int flags,uint access,IntPtr security);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr handle);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateProcess(string app,StringBuilder cmd,IntPtr sa,IntPtr ta,bool inherit,uint flags,IntPtr env,string dir,ref Startup startup,out Info info);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static string name;
        internal static Process Start(string path,string argument) {
            var options=new Startup{size=Marshal.SizeOf(typeof(Startup)),desktop=name};
            Info info;
            if(!CreateProcess(path,new StringBuilder("\""+path+"\" "+argument),IntPtr.Zero,IntPtr.Zero,true,0,IntPtr.Zero,null,ref options,out info))
                throw new System.ComponentModel.Win32Exception();
            try {var p=Process.GetProcessById(info.pid); var keep=p.Handle;return p;}
            finally {CloseHandle(info.thread);CloseHandle(info.process);}
        }
        internal static int Run(string[] args,Func<int> action) {
            if(args.Length==1){name=args[0];return action();}
            name="SmallKeyTests"+Guid.NewGuid().ToString("N");
            var h=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x1FF,IntPtr.Zero);
            if(h==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try {
                using(var p=Start(Process.GetCurrentProcess().MainModule.FileName,name)) {
                    p.WaitForExit();return p.ExitCode;
                }
            } finally {CloseDesktop(h);}
        }
    }
}
