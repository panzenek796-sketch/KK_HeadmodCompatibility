using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

internal static class CharacterProfiles {
    static readonly Dictionary<string,string[]> rows=new Dictionary<string,string[]>();
    static Type chaType; static bool loaded; internal static string Status="";
    static string PathName {get{return Path.Combine(Paths.ConfigPath,"HeadmodCompatibility.CharacterProfiles.txt");}}
    static object Member(object o,string n){if(o==null)return null;BindingFlags f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;PropertyInfo p=o.GetType().GetProperty(n,f);if(p!=null)return p.GetValue(o,null);FieldInfo x=o.GetType().GetField(n,f);return x==null?null:x.GetValue(o);}
    internal static string Key(SkinnedMeshRenderer r){try{if(chaType==null)chaType=AccessTools.TypeByName("ChaControl");Type t=chaType;if(t==null||r==null)return null;Component c=null;for(Transform x=r.transform;x!=null;x=x.parent){c=x.gameObject.GetComponent(t);if(c!=null)break;}object file=Member(c,"chaFile"), param=Member(file,"parameter"), face=Member(Member(file,"custom"),"face");string first=Member(param,"firstname") as string,last=Member(param,"lastname") as string;object head=Member(face,"headId");if(string.IsNullOrEmpty(first)&&string.IsNullOrEmpty(last)||head==null)return null;Array shape=Member(face,"shapeValueFace") as Array;if(shape==null||shape.Length==0)return null;StringBuilder s=new StringBuilder();s.Append(first).Append('\n').Append(last).Append('\n').Append(head);foreach(object v in shape)s.Append('|').Append(Convert.ToString(v,CultureInfo.InvariantCulture));return Convert.ToBase64String(Encoding.UTF8.GetBytes(s.ToString()));}catch{return null;}}
    internal static bool Identity(Component owner,out object file,out object face,out int slot){file=null;face=null;slot=-1;try{file=Member(owner,"chaFile");face=Member(Member(file,"custom"),"face");object id=Member(face,"headId");if(id==null)return false;slot=Convert.ToInt32(id);return true;}catch{return false;}}
    internal static bool SameIdentity(Component owner,object file,object face,int slot){object f,h;int n;return Identity(owner,out f,out h,out n)&&object.ReferenceEquals(f,file)&&object.ReferenceEquals(h,face)&&n==slot;}
    internal static bool SaveChecked(string key,string section,float[] values){Save(key,section,values);return Status=="Profiles saved";}
    static void Init(){if(loaded)return;loaded=true;try{if(!File.Exists(PathName))return;foreach(string line in File.ReadAllLines(PathName)){string[] p=line.Split('\t');if(p.Length==3)rows[p[0]+":"+p[1]]=p[2].Split(',');}}catch(Exception e){Status="Profile read failed: "+e.Message;}}
    internal static float[] Read(string key,string section,int count){Init();string[] p;if(key==null||!rows.TryGetValue(key+":"+section,out p)||p.Length!=count)return null;float[] v=new float[count];for(int i=0;i<count;i++)if(!float.TryParse(p[i],NumberStyles.Float,CultureInfo.InvariantCulture,out v[i])||float.IsNaN(v[i])||float.IsInfinity(v[i]))return null;return v;}
    internal static void Save(string key,string section,float[] values){Init();if(key==null){Status="Card identity unavailable; not saved";return;}string[] p=new string[values.Length];for(int i=0;i<p.Length;i++)p[i]=values[i].ToString("R",CultureInfo.InvariantCulture);rows[key+":"+section]=p;Flush();}
    internal static void Delete(string key,string section){Init();if(key==null)return;rows.Remove(key+":"+section);Flush();}
    static void Flush(){try{List<string> lines=new List<string>();foreach(KeyValuePair<string,string[]> e in rows){int i=e.Key.LastIndexOf(':');lines.Add(e.Key.Substring(0,i)+"\t"+e.Key.Substring(i+1)+"\t"+string.Join(",",e.Value));}string tmp=PathName+".tmp";File.WriteAllLines(tmp,lines.ToArray());if(File.Exists(PathName))File.Replace(tmp,PathName,null);else File.Move(tmp,PathName);Status="Profiles saved";}catch(Exception e){Status="Profile write failed: "+e.Message;}}
}
