using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;
namespace SmallKey {
    // Swift encodes dictionaries with enum keys as alternating keys and values.
    // Carbon Command bindings have no Windows equivalent. Preserve them when editing other slots.
    internal static class KeyMap {
        static readonly string[] actions={"toggle","login","password","both","code"};
        static readonly int[] carbon={0,11,8,2,14,3,5,4,34,38,40,37,46,45,31,35,12,15,1,17,32,9,13,7,16,6,
            29,18,19,20,21,23,22,26,28,25,122,120,99,118,96,97,98,100,101,109,103};
        static readonly JavaScriptSerializer json=new JavaScriptSerializer{RecursionLimit=6};
        static int Win(int i){return i<26?65+i:i<36?48+i-26:112+i-36;}
        static Dictionary<string,int[]> Parse(string text){
            object obj=json.DeserializeObject(text);
            var a=obj as object[];
            if(a==null) a=((Dictionary<string,object>)obj).SelectMany(pair=>new object[]{pair.Key,pair.Value}).ToArray();
            var result=new Dictionary<string,int[]>();
            for(int i=0;i<a.Length;i+=2){
                string key=(string)a[i];var pair=(Dictionary<string,object>)a[i+1];
                int code=(int)pair["keyCode"],flags=(int)pair["flags"];
                if(!actions.Contains(key) || !carbon.Contains(code) || (flags&~0x1B00)!=0 ||
                    new[]{0x100,0x200,0x800,0x1000}.Count(m=>(m&flags)!=0)<2 ||
                    result.Values.Any(v=>v[0]==code && v[1]==flags))throw new InvalidDataException();
                result.Add(key,new[]{code,flags});
            }
            return result;
        }
        internal static Keys[] Read(string text){
            var keys=new Keys[actions.Length];
            foreach(var pair in Parse(text)){
                int f=pair.Value[1];if((f&0x100)!=0)continue;
                var key=(Keys)Win(Array.IndexOf(carbon,pair.Value[0]));
                if((f&0x1000)!=0)key|=Keys.Control;
                if((f&0x800)!=0)key|=Keys.Alt;
                if((f&0x200)!=0)key|=Keys.Shift;
                keys[Array.IndexOf(actions,pair.Key)]=key;
            }
            return keys;
        }
        internal static string Write(Keys[] keys,string previous){
            var old=Parse(previous);var result=new List<object>();
            for(int i=0;i<actions.Length;i++){
                var k=keys[i];int[] cmd;
                if(k==Keys.None){
                    if(!old.TryGetValue(actions[i],out cmd) || (cmd[1]&0x100)==0)continue;
                    result.Add(actions[i]);result.Add(new {keyCode=cmd[0],flags=cmd[1]});continue;
                }
                if(!ShortcutDialog.Suitable(k))throw new InvalidDataException();
                int j=Enumerable.Range(0,carbon.Length).Single(n=>Win(n)==(int)(k&Keys.KeyCode));
                int flags=((k&Keys.Control)==0?0:0x1000)|((k&Keys.Alt)==0?0:0x800)|((k&Keys.Shift)==0?0:0x200);
                result.Add(actions[i]);result.Add(new {keyCode=carbon[j],flags=flags});
            }
            return json.Serialize(result);
        }
    }
}
