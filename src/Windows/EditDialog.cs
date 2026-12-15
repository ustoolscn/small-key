using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.IO;

namespace SmallKey {
    internal sealed class EditDialog:Frame {
        readonly TextBox note=new TextBox(),login=new TextBox(),secret=new TextBox();
        internal string Saved;
        internal EditDialog(Vault vault,Entry item,string[] categories,string initial) {
            bool fresh=item==null;
            Header(fresh?"新增":"编辑",354,478);
            int y=55;
            foreach(var field in new[]{note,login,secret}){
                string label=field==note?"备注":field==login?"账号":fresh?"密码":"密码   ·   留空保留原密码";
                Say(label,20,y,310,24);
                InputBox(field,20,y+24,314,36,null);field.ShortcutsEnabled=false;
                field.MaxLength=field==note?200:field==login?512:1024;
                field.ContextMenu=new ContextMenu();
                if(field==secret) {field.UseSystemPasswordChar=true;field.ImeMode=ImeMode.Disable;}
                y+=72;
            }
            // Permit deliberate paste into the editor. Copy/cut are disabled here.
            foreach(var field in new[]{note,login,secret}) field.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Modifiers==Keys.Control && e.KeyCode==Keys.V) {
                    e.SuppressKeyPress=true;
                    try {((TextBox)sender).Paste();}catch{}
                }
                if(e.Modifiers==Keys.Control && e.KeyCode==Keys.A) ((TextBox)sender).SelectAll();
            };
            if(!fresh){note.Text=item.Title;login.Text=item.Login;}
            Say("分类    ·    可直接输入新名称",20,270,314,24);
            var category=Categories(categories,fresh?initial:item.Category,20,295,314);
            Totp binding=fresh?null:item.Otp;
            var bind=Cmd(binding==null?"＋ 绑定验证器":"管理验证器",20,345,142,38,delegate{});
            Say("可只保存验证器",173,347,160,33);
            bind.Click+=delegate{
                using(var d=new BindDialog(binding)){
                    if(d.ShowDialog(this)!=DialogResult.OK)return;
                    binding=d.Result;bind.Text=binding==null?"＋ 绑定验证器":"管理验证器";
                    if(binding!=null) {
                        if(note.Text=="" && binding.Issuer!="")note.Text=binding.Issuer;
                        if(login.Text=="" && binding.Label!="")login.Text=binding.Label;
                    }
                }
            };
            Cmd("取消",118,414,89,40,Close);
            var save=Cmd("保存",216,414,118,40,delegate{},true);
            save.Click+=delegate {
                try {
                    Saved=vault.Save(fresh?null:item.Id,note.Text,login.Text,secret.Text,category.Text,binding);
                    DialogResult=DialogResult.OK;
                } catch(ArgumentException ex){MessageBox.Show(this,ex.Message,"请检查");}
                catch {MessageBox.Show(this,"未保存，请检查本机账号库和文件权限。","小密");}
            };
            Shown+=delegate {Activate();note.Focus();};
            FormClosed+=delegate {secret.Clear();};
        }
    }

}
