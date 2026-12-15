using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
namespace SmallKey {
    internal sealed class KeyDialog:Frame {
        internal KeyDialog(Vault vault) {
            Header("DeepSeek 设置",422,245);
            Say((vault.Key.Length>0)?"已配置。输入新密钥可替换。":"粘贴自己的 DeepSeek API Key。",20,55,382,22);
            var box=new TextBox{UseSystemPasswordChar=true,MaxLength=512};
            InputBox(box,20,84,382,38,null);
            Say("密钥明文保存在本机 SQLite 库。保存不会发起请求。",20,128,385,33);
            Cmd("清除密钥",20,184,100,39,delegate {
                try {vault.Key="";Close();}catch {MessageBox.Show(this,"未能清除密钥。");}
            });
            Cmd("保存密钥",296,184,106,39,delegate {
                try {string k=box.Text.Trim();if(!System.Text.RegularExpressions.Regex.IsMatch(k,@"\A[A-Za-z0-9._\-]{8,512}\z"))throw new RuleException("请检查密钥格式。");vault.Key=k;Close();}
                catch(RuleException ex){MessageBox.Show(this,ex.Message);}
                catch {MessageBox.Show(this,"未能保存密钥。");}
            },true);
            FormClosed+=delegate{box.Clear();};
        }
    }
    internal sealed class OrganizeDialog:Frame {
        readonly TextBox input=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=24000};
        readonly DataGridView grid=new DataGridView();
        readonly CheckBox reveal=new CheckBox{Text="显示密码",ForeColor=Palette.Dim,Font=Palette.Font(9)};
        readonly Label state;
        readonly ComboBox category;
        readonly Tap local,online,save,config;
        bool busy; readonly Vault vault;
        internal string Saved;
        internal OrganizeDialog(Vault vault,string[] categories,string initial) {
            this.vault=vault; int h=Math.Max(445,Math.Min(558,(int)(Screen.PrimaryScreen.WorkingArea.Height/scale)-24));
            Header("AI 整理",590,h);
            config=Cmd("密钥设置",438,14,90,30,Configure);
            Say("粘贴一段文字，可含多组。请勿粘贴验证器密钥。",20,50,550,24);
            InputBox(input,20,79,550,86,null);
            local=Cmd("本地拆分",20,176,109,34,()=>Run(false));
            online=Cmd("用 DeepSeek 整理",138,176,164,34,()=>Run(true),true);
            Say("仅点此按钮联网，按官方账号计费",316,176,260,34);
            Say("仅发送编号、行序和类型。原文留在本机。双击下表可修改。",20,216,552,23);
            grid.AutoGenerateColumns=false;grid.AllowUserToAddRows=false;grid.AllowUserToResizeRows=false;
            grid.AllowUserToDeleteRows=true;grid.MultiSelect=false;grid.RowHeadersVisible=false;
            grid.BackgroundColor=Palette.Mint;grid.DefaultCellStyle.BackColor=Palette.Paper;grid.DefaultCellStyle.ForeColor=Palette.Ink;grid.BorderStyle=BorderStyle.None;grid.GridColor=Palette.Line;
            grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersDefaultCellStyle.BackColor=Palette.Mint;
            grid.ColumnHeadersDefaultCellStyle.ForeColor=Palette.Teal;
            grid.DefaultCellStyle.SelectionBackColor=Palette.Mint;grid.DefaultCellStyle.SelectionForeColor=Palette.Ink;
            grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
            grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
            grid.RowTemplate.Height=S(31);grid.ColumnHeadersHeight=S(31);
            foreach(string label in new[]{"备注","账号","密码"})grid.Columns.Add(new DataGridViewTextBoxColumn{
                HeaderText=label,SortMode=DataGridViewColumnSortMode.NotSortable});
            grid.CellFormatting+=delegate(object sender,DataGridViewCellFormattingEventArgs e){
                if(!reveal.Checked && e.ColumnIndex==2 && !String.IsNullOrEmpty(e.Value as string)){e.Value="••••••••";e.FormattingApplied=true;}
            };
            grid.EditingControlShowing+=delegate(object sender,DataGridViewEditingControlShowingEventArgs e){
                var b=e.Control as TextBox;
                if(b!=null){b.UseSystemPasswordChar=false;b.ShortcutsEnabled=true;}
            };
            grid.CellBeginEdit+=delegate(object sender,DataGridViewCellCancelEventArgs e) {
                if(e.ColumnIndex==2 && !reveal.Checked){e.Cancel=true;state.Text="请先勾选「显示密码」再修改。";}
            };
            reveal.CheckedChanged+=delegate{grid.EndEdit();grid.Invalidate();};
            Place(grid,20,246,550,h-386);
            Place(reveal,20,h-133,114,33);
            Cmd("删此行",139,h-131,81,31,()=>{if(grid.CurrentRow!=null)grid.Rows.RemoveAt(grid.CurrentRow.Index);});
            Say("归入",275,h-132,46,35);
            category=Categories(categories,initial,326,h-134,244);
            state=Say("",20,h-92,550,32);
            Cmd("取消",345,h-55,88,37,Close);
            save=Cmd("确认保存",441,h-55,129,37,delegate {
                if(busy || grid.Rows.Count==0)return;
                grid.EndEdit();
                var drafts=grid.Rows.Cast<DataGridViewRow>().Select(row=>new Draft{
                    Note=Convert.ToString(row.Cells[0].Value),Login=Convert.ToString(row.Cells[1].Value),Secret=Convert.ToString(row.Cells[2].Value)
                }).ToList();
                try {Saved=vault.Batch(drafts,category.Text);DialogResult=DialogResult.OK;}
                catch(ArgumentException ex){state.Text=ex.Message;}
                catch {state.Text="未保存，请检查内容与文件权限。";}
            },true);
            input.TextChanged+=delegate{grid.Rows.Clear();save.Enabled=false;Status();};
            FormClosed+=delegate {input.Clear();grid.Rows.Clear();};
            save.Enabled=false;Status();
        }
        void Status(){state.Text=(vault.Key.Length>0)?"已配置密钥。请核对拆分结果再保存。":"未配置密钥，本地拆分可离线使用。";}
        void Configure(){using(var d=new KeyDialog(vault))d.ShowDialog(this);Status();}
        async void Run(bool remote) {
            if(busy)return;
            if(remote && !(vault.Key.Length>0)){Configure();return;}
            busy=true;config.Enabled=local.Enabled=online.Enabled=save.Enabled=input.Enabled=false;
            grid.Rows.Clear();state.Text=remote?"正在请求官方 DeepSeek…":"正在本地拆分…";
            try {
                var pieces=Organizer.Split(input.Text);
                var rows=remote?await Organizer.Online(pieces,vault.Key):Organizer.Local(pieces);
                if(IsDisposed)return;
                foreach(var item in rows)grid.Rows.Add(item.Note,item.Login,item.Secret);
                state.Text=(remote?"DeepSeek 已返回":"已离线拆分")+" "+rows.Count+" 条。请核对每一列，尤其是密码和标点。";
            }catch(RuleException ex){if(!IsDisposed)state.Text=ex.Message;}
            catch {if(!IsDisposed)state.Text="无法整理，请检查输入或重新设置密钥。";}
            finally {
                busy=false;
                if(!IsDisposed){config.Enabled=local.Enabled=online.Enabled=input.Enabled=true;save.Enabled=grid.Rows.Count>0;}
            }
        }
    }
}
