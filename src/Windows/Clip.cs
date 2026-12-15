using System;
using System.Runtime.InteropServices;
namespace SmallKey {
    internal static class Clip {
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr memory);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string format);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr block);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr block);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr block);
        // The tests substitute an in-memory clipboard on the private desktop.
        internal static Func<IntPtr,bool> Open=OpenClipboard;
        internal static Func<bool> Close=CloseClipboard,Empty=EmptyClipboard;
        internal static Func<uint> Version=GetClipboardSequenceNumber;
        internal static Func<IntPtr> Owner=GetClipboardOwner;
        internal static Action<uint,string> Write=Put;
        static uint sequence;
        static void Put(uint format,string text) {
            if(format==0) throw new InvalidOperationException();
            IntPtr memory=GlobalAlloc(0x42,(UIntPtr)((text.Length+1)*2));
            if(memory==IntPtr.Zero)throw new OutOfMemoryException();
            try {
                IntPtr ptr=GlobalLock(memory);
                if(ptr==IntPtr.Zero)throw new InvalidOperationException();
                try { for(int i=0;i<text.Length;i++)Marshal.WriteInt16(ptr,i*2,(short)text[i]); }
                finally{GlobalUnlock(memory);}
                if(SetClipboardData(format,memory)==IntPtr.Zero)throw new InvalidOperationException();
                memory=IntPtr.Zero;
            } finally {if(memory!=IntPtr.Zero)GlobalFree(memory);}
        }
        internal static void Copy(IntPtr owner,string value,bool expire) {
            if(!Open(owner))throw new RuleException("剪贴板被占用，请稍后再试。");
            try {
                if(!Empty())throw new InvalidOperationException();
                Write(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"),"1");
                Write(RegisterClipboardFormat("CanIncludeInClipboardHistory"),"\0");
                Write(RegisterClipboardFormat("CanUploadToCloudClipboard"),"\0");
                Write(13,value);
            } finally {
                Close();
            }
            sequence=expire?Version():0;
        }
        internal static bool Clear(IntPtr owner) {
            if(sequence==0) return true;
            if(!Open(owner)) return false;
            try {
                if(Owner()==owner && Version()==sequence && !Empty())return false;
                sequence=0;return true;
            } finally {Close();}
        }
    }
}
