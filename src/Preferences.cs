using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal class Options
{
    internal const string DefaultFood="炒鸡面";
    public string food_name {get;set;}
    public bool auto_noodles {get;set;}
    public string collectible_name {get;set;}
    public string collect_key {get;set;}
    public int collect_interval_seconds {get;set;}
    public int collect_confirm_timeout_seconds {get;set;}
    public string goods_name_1 {get;set;}
    public string goods_name_2 {get;set;}
    public int stop_after_minutes {get;set;}
    public int goods1_threshold {get;set;}
    public int goods2_threshold {get;set;}
    public Options() { food_name=DefaultFood;collectible_name="苍耳";collect_key="1";collect_interval_seconds=280;collect_confirm_timeout_seconds=5;goods_name_1="";goods_name_2=""; }
    public void Validate()
    {
        if(auto_noodles && String.IsNullOrEmpty(food_name))throw new ArgumentException("请在食物下拉框中选择要自动食用的食物。");
        if(String.IsNullOrWhiteSpace(collectible_name)) throw new ArgumentException("请填写采集物名称。");
        Binding.Parse(collect_key);
        if(collect_interval_seconds<1 || collect_confirm_timeout_seconds<1 || stop_after_minutes<0 || goods1_threshold<0 || goods2_threshold<0)
            throw new ArgumentException("请检查间隔、识别时间和停止条件。");
        if((goods1_threshold>0 && String.IsNullOrWhiteSpace(goods_name_1)) || (goods2_threshold>0 && String.IsNullOrWhiteSpace(goods_name_2)))
            throw new ArgumentException("使用物品数量上限时，请填写对应的物品名。");
    }
}
internal static class Preferences
{
    const string PathKey=@"Software\YYSH\Native";
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    internal static void Save(string key,object data)
    {
        using(var section=Registry.CurrentUser.CreateSubKey(PathKey)) section.SetValue(key,json.Serialize(data));
    }
    static string Saved(string key) {
        using(var section=Registry.CurrentUser.OpenSubKey(PathKey)) return section==null?null:section.GetValue(key) as string;
    }
    static string Legacy(string file)
    {
        var dir=AppDomain.CurrentDomain.BaseDirectory;
        return new[]{Path.Combine(dir,file),Path.Combine(dir,"YYSH","1.0.1",file),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"YYSH","1.0.1",file)}.FirstOrDefault(File.Exists);
    }
    internal static Options Load()
    {
        var saved=Saved("Settings"); if(saved!=null) return json.Deserialize<Options>(saved)??new Options();
        var options=new Options(); var legacy=Legacy("config.ini");
        if(legacy!=null) foreach(var line in File.ReadLines(legacy)) {
            int index=line.IndexOf('='); if(index<1) continue;
            var field=typeof(Options).GetProperty(line.Substring(0,index).Trim());
            if(field==null) continue;
            string value=line.Substring(index+1).Trim(); int number;
            if(field.PropertyType==typeof(string)) field.SetValue(options,value,null);
            else if(field.PropertyType==typeof(int) && Int32.TryParse(value,out number)) field.SetValue(options,number,null);
        }
        return options;
    }
    internal static Dictionary<string,Options> Presets()
    {
        var data=Saved("Presets");
        if(data==null) { var path=Legacy("presets.json"); if(path!=null) data=File.ReadAllText(path); }
        return data==null?new Dictionary<string,Options>():json.Deserialize<Dictionary<string,Options>>(data)??new Dictionary<string,Options>();
    }
}
