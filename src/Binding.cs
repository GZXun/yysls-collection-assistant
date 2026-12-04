using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// The scan code and extended bit distinguish the top row, keypad and right-hand modifiers.
internal sealed class Binding
{
    internal readonly int Vk, Scan;
    internal readonly bool Extended;
    internal readonly MouseButtons Mouse;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetKeyNameText(int value,StringBuilder buffer,int capacity);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);

    Binding(int vk,int scan,bool extended,MouseButtons mouse) { Vk=vk;Scan=scan;Extended=extended;Mouse=mouse; }
    internal static Binding Keyboard(int vk,int scan,bool extended)
    {
        if(vk<8 || vk>254 || scan<0 || scan>255) throw new ArgumentException("请重新点击采集按键，录入一个按键。");
        return new Binding(vk,scan,extended,MouseButtons.None);
    }
    internal static Binding Pointer(MouseButtons mouse) { return new Binding(0,0,false,mouse); }
    internal string Value {
        get {return Mouse!=MouseButtons.None ? "mouse:"+Mouse : String.Format(CultureInfo.InvariantCulture,"key:{0}:{1}:{2}",Vk,Scan,Extended?1:0);}
    }
    internal static Binding Parse(string value)
    {
        string s=(value??"").Trim();
        if(s.Length==1 && ((s[0]>='0' && s[0]<='9') || (Char.ToUpperInvariant(s[0])>='A' && Char.ToUpperInvariant(s[0])<='Z'))) {
            int vk=Char.ToUpperInvariant(s[0]);
            return Keyboard(vk,(int)MapVirtualKey((uint)vk,0),false);
        }
        string[] parts=s.Split(':');
        if(parts.Length==2 && parts[0]=="mouse") {
            foreach(MouseButtons b in new[]{MouseButtons.Left,MouseButtons.Right,MouseButtons.Middle,MouseButtons.XButton1,MouseButtons.XButton2})
                if(parts[1]==b.ToString()) return Pointer(b);
        }
        int v,k;
        if(parts.Length==4 && parts[0]=="key" && Int32.TryParse(parts[1],out v) && Int32.TryParse(parts[2],out k) && (parts[3]=="0" || parts[3]=="1"))
            return Keyboard(v,k,parts[3]=="1");
        throw new ArgumentException("请点击采集按键框，按一下要绑定的键。");
    }
    internal string Label {
        get {
            switch(Mouse) {
                case MouseButtons.Left:return "鼠标左键";
                case MouseButtons.Right:return "鼠标右键";
                case MouseButtons.Middle:return "鼠标中键";
                case MouseButtons.XButton1:return "鼠标侧键 1";
                case MouseButtons.XButton2:return "鼠标侧键 2";
            }
            if(Vk>=48 && Vk<=57) return "主键盘 "+(char)Vk;
            if(Vk>=96 && Vk<=105) return "小键盘 "+(Vk-96);
            var name=new StringBuilder(100);
            return GetKeyNameText((Scan<<16)|(Extended?1<<24:0),name,name.Capacity)>0 ? name.ToString() : ((Keys)Vk).ToString();
        }
    }
}

internal sealed class BindingBox : TextBox
{
    Binding selected=Binding.Parse("1");
    bool recording;
    internal BindingBox() { ReadOnly=true; Width=240; Cursor=Cursors.Hand; ShortcutsEnabled=false; Text=selected.Label; AccessibleName="采集按键"; }
    internal string Value {
        get { return selected.Value; }
        set { selected=Binding.Parse(value); EndRecording(); }
    }
    void EndRecording() { recording=false; Text=selected.Label;Select(0,0); }
    protected override void OnLeave(EventArgs e) { EndRecording();base.OnLeave(e); }
    protected override bool IsInputKey(Keys keyData) { return recording || base.IsInputKey(keyData); }
    bool RecordKey(ref Message m) {
        if(!recording || (m.Msg!=0x100 && m.Msg!=0x104)) return false;
        int vk=m.WParam.ToInt32();
        if(vk!=(int)Keys.Escape) {
            long data=m.LParam.ToInt64(); selected=Binding.Keyboard(vk,(int)((data>>16)&255),(data&(1L<<24))!=0);
        }
        EndRecording();return true;
    }
    protected override bool ProcessCmdKey(ref Message m,Keys data) { return RecordKey(ref m) || base.ProcessCmdKey(ref m,data); }
    protected override void WndProc(ref Message m) {
        if(RecordKey(ref m)) return;
        MouseButtons b=MouseButtons.None;
        switch(m.Msg) {
            case 0x201: case 0x203:b=MouseButtons.Left;break;
            case 0x204: case 0x206:b=MouseButtons.Right;break;
            case 0x207: case 0x209:b=MouseButtons.Middle;break;
            case 0x20B: case 0x20D:b=((m.WParam.ToInt64()>>16)&65535)==1?MouseButtons.XButton1:MouseButtons.XButton2;break;
            case 0x20C:m.Result=new IntPtr(1);return;
            case 0x7B:return; // no edit menu on the recording field
        }
        if(b!=MouseButtons.None) {
            Focus();
            if(recording) {selected=Binding.Pointer(b);EndRecording();}
            else if(b==MouseButtons.Left) {recording=true;Text="请按键或鼠标侧键（Esc 取消）";}
            m.Result=new IntPtr(1);return;
        }
        base.WndProc(ref m);
    }
}
