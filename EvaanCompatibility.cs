using System;
using System.Collections;
using System.Reflection;
using System.Xml;
using System.IO;
using System.Globalization;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("local.evaan.kkpe.compat", "Evaan KKPE Compatibility", "0.9.51")]
public class EvaanCompatibility : BaseUnityPlugin {
    static EvaanCompatibility self;
    Harmony harmony;
    static FieldInfo renderers, names, origins, corrections, meshRenderer, linked, linkKeys, linkList, blendNames;
    static MethodInfo getName, nonDirty;
    static bool logged;
    static Type chaType, extendedSaveType; static bool extendedSaveSearched;
    static MethodInfo resolveHead;
    static readonly Hashtable decisions=new Hashtable();
    static readonly Hashtable detectedFamilies=new Hashtable();
    internal static string DetectedFamily(SkinnedMeshRenderer skin) {
      IsEvaanSkin(skin);

      try { for(Transform t=skin.transform;t!=null;t=t.parent) { Component c=t.gameObject.GetComponent(chaType); if(c==null)continue; object id=Member(Member(Member(Member(c,"chaFile"),"custom"),"face"),"headId"); if(id!=null){int slot=Convert.ToInt32(id); string family=detectedFamilies[slot] as string ?? "Unresolved"; if(family=="Other/Unresolved" && NewbieCompatible(c,slot))return "NewBie"; return family=="Other/Unresolved" && RaeCompatible(c,slot)?"Rae (compatible headmod)":family;} } } catch {} return "Unresolved";
    }
    // Card authorship is independent of headmod compatibility.
    static bool IsRaeCard(object file) { return HasCardAuthor(file, "Rae", "frecklerae"); }
    static bool HasCardAuthor(object file,string first,string second) {
      try {
        if(file==null)return false;
        if(!extendedSaveSearched){extendedSaveSearched=true;extendedSaveType=AccessTools.TypeByName("ExtensibleSaveFormat.ExtendedSave");}Type ext=extendedSaveType;
        if(ext==null)return false;
        foreach(MethodInfo m in ext.GetMethods(BindingFlags.Public|BindingFlags.Static)) {
          if(m.Name!="GetExtendedDataById")continue;
          ParameterInfo[] ps=m.GetParameters();
          if(ps.Length!=2||ps[1].ParameterType!=typeof(string)||!ps[0].ParameterType.IsInstanceOfType(file))continue;
          object data=m.Invoke(null,new object[]{file,"marco.authordata"});
          IDictionary dict=Member(data,"data") as IDictionary;
          if(dict==null)return false;
          byte[] bytes=dict["Authors"] as byte[];
          if(bytes==null||bytes.Length==0)return false;
          // AuthorData stores a MessagePack array of UTF-8 strings.
          int i=0,count=bytes[i++];
          if((count&240)==144)count&=15;
          else if(count==220&&bytes.Length>=3){count=(bytes[i]<<8)|bytes[i+1];i+=2;}
          else return false;
          bool rae=false;
          for(int j=0;j<count;j++) {
            if(i>=bytes.Length)return false;
            int n=bytes[i++];
            if((n&224)==160)n&=31;
            else if(n==217&&i<bytes.Length)n=bytes[i++];
            else if(n==218&&i+1<bytes.Length){n=(bytes[i]<<8)|bytes[i+1];i+=2;}
            else return false;
            if(n>bytes.Length-i)return false;
            string a=System.Text.Encoding.UTF8.GetString(bytes,i,n);i+=n;
            if(string.Equals(a,first,StringComparison.OrdinalIgnoreCase)||string.Equals(a,second,StringComparison.OrdinalIgnoreCase))rae=true;
          }
          return i==bytes.Length&&rae;
        }
      }catch{}return false;
    }
    internal static bool IsRaeRenderer(SkinnedMeshRenderer skin) {
      try { if(skin!=null&&chaType!=null)for(Transform t=skin.transform;t!=null;t=t.parent){Component c=t.gameObject.GetComponent(chaType);if(c!=null)return IsRaeCard(Member(c,"chaFile"));} }catch{}return false;
    }
    // Do not cache author-dependent acceptance by head slot: different cards share slots.
    static object Member(object obj,string name) {
      if(obj==null) return null;
      PropertyInfo p=obj.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
      if(p!=null) return p.GetValue(obj,null);
      FieldInfo f=obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
      return f==null?null:f.GetValue(obj);
    }
    static bool IsEvaanOwner(object r) {
      try {
        return IsEvaanSkin((SkinnedMeshRenderer)meshRenderer.GetValue(r));
      } catch(Exception ex) { if(!detectionError){detectionError=true;self.Logger.LogWarning(ex.Message);} return false; }
    }
    internal static bool IsEvaanSkin(SkinnedMeshRenderer skin) {
      try {
        if(skin==null) return false;
        if(object.ReferenceEquals(chaType,null)) chaType=AccessTools.TypeByName("ChaControl");
        if(object.ReferenceEquals(chaType,null)) return false;
        Component owner=null;
        for(Transform t=skin.transform;t!=null;t=t.parent) {
          owner=t.gameObject.GetComponent(chaType); if(owner!=null) break;
        }
        if(owner==null) return false;
        object face=Member(Member(Member(owner,"chaFile"),"custom"),"face");
        object id=Member(face,"headId"); if(id==null) return false;
        int slot=Convert.ToInt32(id);
        if(decisions.ContainsKey(slot)) return (bool)decisions[slot] || NewbieCompatible(owner,slot) || RaeCompatible(owner,slot);
        if(resolveHead==null) {
          Type u=AccessTools.TypeByName("Sideloader.AutoResolver.UniversalAutoResolver");
          if(object.ReferenceEquals(u,null)) return false;
          resolveHead=AccessTools.Method(u,"TryGetResolutionInfo",new Type[]{typeof(string),typeof(int)});
          if(resolveHead==null) return false;
        }
        object info=resolveHead.Invoke(null,new object[]{"ChaFileFace.headId",slot});
        string guid=Member(info,"GUID") as string;
        string author=Member(info,"Author") as string;
        bool newbie=string.Equals(guid,"garnet_head_123_123",StringComparison.OrdinalIgnoreCase) || string.Equals(author,"NewBie",StringComparison.OrdinalIgnoreCase) || string.Equals(guid,"Asuka_koukawa_head_123_123",StringComparison.OrdinalIgnoreCase) || string.Equals(guid,"Eleonor_head_123_123",StringComparison.OrdinalIgnoreCase) || string.Equals(guid,"larva_tiamat_Head",StringComparison.OrdinalIgnoreCase) || string.Equals(guid,"Rinko_Akiyama_123_123",StringComparison.OrdinalIgnoreCase);
        bool accepted=info!=null && !string.IsNullOrEmpty(guid) && (newbie || string.Equals(author,"Evaan",StringComparison.OrdinalIgnoreCase) || string.Equals(guid,"Evaan.FNAF",StringComparison.OrdinalIgnoreCase) || guid.StartsWith("Evaan.",StringComparison.OrdinalIgnoreCase));
        string family=accepted?(newbie?"NewBie":"Evaan"):"Other/Unresolved";
        if(info!=null && !string.IsNullOrEmpty(guid) && (string.Equals(author,"KG Kurohitosagi",StringComparison.OrdinalIgnoreCase)||string.Equals(guid,"KG Mods Blackcat",StringComparison.OrdinalIgnoreCase)||string.Equals(guid,"KG Mods Jubilee Head",StringComparison.OrdinalIgnoreCase)||string.Equals(guid,"KG Mods Shion Head",StringComparison.OrdinalIgnoreCase)||string.Equals(guid,"KG Mods OW2 Mei",StringComparison.OrdinalIgnoreCase))) { family="KG Kurohitosagi (experimental expressions)"; accepted=true; }
        if(info!=null && !string.IsNullOrEmpty(guid) && (string.Equals(author,"NASCA",StringComparison.OrdinalIgnoreCase)||string.Equals(guid,"spidermecha_headmod",StringComparison.OrdinalIgnoreCase)||string.Equals(guid,"archerwomaan_headmod",StringComparison.OrdinalIgnoreCase))) { family="NASCA (experimental expressions)"; accepted=true; }
        if(info!=null && string.Equals(guid,"pk_mama463433584",StringComparison.OrdinalIgnoreCase)) { family="Haruno Chika (experimental expressions)"; accepted=true; }
        if(info!=null || slot<100000000) { decisions[slot]=accepted; detectedFamilies[slot]=family; }
        self.Logger.LogInfo("Headmod detection: headId="+slot+", GUID="+guid+", author="+author+", accepted="+accepted+", family="+family);
        return accepted || NewbieCompatible(owner,slot) || RaeCompatible(owner,slot);
      } catch(Exception ex) { if(!detectionError){detectionError=true;self.Logger.LogWarning("Evaan detection failed: "+ex.Message);} return false; }
    }
    static bool NewbieCompatible(Component owner,int slot) {
      if(owner==null || slot<100000000 || resolveHead==null)return false;
      object info=resolveHead.Invoke(null,new object[]{"ChaFileFace.headId",slot});
      if(info==null || string.IsNullOrEmpty(Member(info,"GUID") as string) || !string.IsNullOrEmpty((Member(info,"Author") as string ?? "").Trim()))return false;
      if(!HasCardAuthor(Member(owner,"chaFile"),"NewBie","NewBie"))return false;
      foreach(SkinnedMeshRenderer r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
        if(r==null || r.name!="cf_O_face" || r.sharedMesh==null)continue;
        Mesh m=r.sharedMesh;
        if(m.blendShapeCount<81)continue;
        bool valid=true;
        foreach(string n in new string[]{"eye_face.f00_def_cl","eye_face.f00_def_op","eye_face.f00_winkl_op","eye_face.f00_winkr_op","kuti_face.f00_def_cl","kuti_face.f00_def_op","kuti_face.f00_a_l_op","kuti_face.f00_o_l_op"})if(m.GetBlendShapeIndex(n)<0){valid=false;break;}
        if(valid){ReportOnce("newbie-card:"+owner.GetInstanceID()+":"+slot,"NewBie fallback accepted: card author and face layout, headId="+slot);return true;}
      }
      return false;
    }
    static bool RaeCompatible(Component owner,int slot) {
      // Require a resolved custom head and a known expression layout, not authorship alone.
      if(owner==null || resolveHead==null)return false;
      object info=resolveHead.Invoke(null,new object[]{"ChaFileFace.headId",slot});
      if(string.IsNullOrEmpty(Member(info,"GUID") as string))return false;
      if(!string.Equals(Member(info,"Author") as string,"Rae",StringComparison.OrdinalIgnoreCase) && !IsRaeCard(Member(owner,"chaFile")))return false;
      foreach(SkinnedMeshRenderer r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
        if(r==null || r.name!="cf_O_face" || r.sharedMesh==null)continue;
        Mesh m=r.sharedMesh;
        bool kg=IsKGMesh(m)&&(m.GetBlendShapeIndex("face.01 adjustment")>=0||m.GetBlendShapeIndex("face.01 empty")>=0)&&m.GetBlendShapeIndex("face.28 empty")>=0;
        bool evaan=m.GetBlendShapeIndex("face.E_Default")>=0&&m.GetBlendShapeIndex("face.E_close")>=0&&m.GetBlendShapeIndex("face.M_Default")>=0&&m.GetBlendShapeIndex("face.M_Default_op")>=0;
        if(kg||evaan){ReportOnce("rae:"+owner.GetInstanceID()+":"+slot,"Rae compatible headmod accepted: headId="+slot);return true;}
      }
      return false;
    }
    internal static bool IsStandardHead(SkinnedMeshRenderer skin) {
      try { if(chaType==null)chaType=AccessTools.TypeByName("ChaControl");Type t=chaType; if(t==null)return false;
        for(Transform x=skin.transform;x!=null;x=x.parent){Component c=x.gameObject.GetComponent(t);if(c==null)continue;object id=Member(Member(Member(Member(c,"chaFile"),"custom"),"face"),"headId");if(id==null)return false;int slot=Convert.ToInt32(id);return slot>=0&&slot<100000000;} }catch{}return false;
    }
    static bool detectionError;
    static PropertyInfo groupRenderer;
    static MethodInfo setByName;
    static string[] source = new string[0], target = new string[0];
    static readonly Hashtable reported = new Hashtable();
    static readonly Hashtable kkpeFrames = new Hashtable();
    static readonly Hashtable kkpeChannels = new Hashtable();
    internal static bool KKPEOwnsChannel(SkinnedMeshRenderer r,string channel) {
      object frame=kkpeChannels[r.GetInstanceID()+":"+channel]; return frame!=null && Time.frameCount-(int)frame<=2;
    }
    static void MarkChannel(SkinnedMeshRenderer r,string name,IDictionary n) {
      string mapped=Map(name,n); string channel=null;
      if(mapped!=null){if(IsKG(n)){int i=(int)n[mapped]; channel=i>=28?"mouth":i>=21?"brow":"eyes";}else if(mapped.StartsWith("face.M_"))channel="mouth";else if(mapped.StartsWith("face.E_"))channel="eyes";else if(mapped.StartsWith("face.B_"))channel="brow";}
      if(kkpeChannels.Count>8192)kkpeChannels.Clear();
      if(channel!=null)kkpeChannels[r.GetInstanceID()+":"+channel]=Time.frameCount;
      else foreach(string c in new string[]{"mouth","eyes","brow"})kkpeChannels[r.GetInstanceID()+":"+c]=Time.frameCount;
    }
    internal static bool KKPEOwns(SkinnedMeshRenderer r) {
      object frame=kkpeFrames[r.GetInstanceID()]; return frame!=null && Time.frameCount-(int)frame<=2;
    }
    static void ReportOnce(string key,string message) {
      if(reported.ContainsKey(key)) return;
      if(reported.Count>=4096) reported.Clear();
      reported[key]=true; self.Logger.LogWarning(message);
    }
    void Awake() {
      self=this;
      try { DefaultFiles.Install(); } catch(Exception ex) { Logger.LogError("Default files: "+ex); }
      LoadMapping();
      LoadMouthLimits();
      LoadTongueLimit();
      try {
        Type e=AccessTools.TypeByName("HSPE.AMModules.BlendShapesEditor");
        if(object.ReferenceEquals(e,null)) throw new Exception("KKPE editor not found");
        Type r=e.GetNestedType("BlendRenderer",BindingFlags.NonPublic);
        Type t=e.GetNestedType("TimelineCompatibility",BindingFlags.Public|BindingFlags.NonPublic);
        Type g=t.GetNestedType("GroupParameter",BindingFlags.NonPublic);
        renderers=AccessTools.Field(e,"_blendRenderers"); names=AccessTools.Field(r,"_blendIndics"); origins=AccessTools.Field(r,"_oriBlendIndex"); corrections=AccessTools.Field(r,"_nonMatchBlendCorrection");
        meshRenderer=AccessTools.Field(r,"_renderer"); linked=AccessTools.Field(r,"_linkedBlendRenderers"); groupRenderer=g.GetProperty("blendRenderer");
        setByName=AccessTools.Method(r,"SetBlendShapeWeight",new Type[]{typeof(string),typeof(float)});
        if(source.Length!=target.Length || groupRenderer==null || setByName==null) throw new Exception("Unexpected KKPE layout");
        linkKeys=AccessTools.Field(r,"_linkKeynames"); linkList=AccessTools.Field(r,"_linkKeynameList"); blendNames=AccessTools.Field(r,"_blendNames");
        getName=AccessTools.Method(r,"GetBlendShapeName",new Type[]{typeof(int)}); nonDirty=AccessTools.Method(r,"NonDirty",new Type[]{typeof(string)});
        harmony=new Harmony("local.evaan.kkpe.compat");
        harmony.Patch(AccessTools.Method(r,"CreateLinkKeynames"),prefix:new HarmonyMethod(typeof(EvaanCompatibility),"CreateKeys"));
        harmony.Patch(AccessTools.Method(r,"SetBlendDirty",new Type[]{typeof(int),typeof(bool)}),prefix:new HarmonyMethod(typeof(EvaanCompatibility),"BeforeDirty"));
        harmony.Patch(AccessTools.Method(e,"RefreshSkinnedMeshRendererList"),postfix:new HarmonyMethod(typeof(EvaanCompatibility),"AfterRefresh"));
        harmony.Patch(AccessTools.Method(t,"ReadGroupValueFromXml"),prefix:new HarmonyMethod(typeof(EvaanCompatibility),"ReadGroup"));
        harmony.Patch(AccessTools.Method(r,"ApplyLink"),prefix:new HarmonyMethod(typeof(EvaanCompatibility),"Link"));
        harmony.Patch(AccessTools.Method(r,"ApplyDirty"),prefix:new HarmonyMethod(typeof(EvaanCompatibility),"BeforeApplyDirty"),postfix:new HarmonyMethod(typeof(EvaanCompatibility),"AfterApplyDirty"));
        try {
          foreach(MethodInfo method in r.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)) {
            if(method.Name!="SetBlendShapeWeight" || method.IsAbstract || method.ContainsGenericParameters) continue;
            ParameterInfo[] args=method.GetParameters();
            if(args.Length!=2 || args[1].ParameterType!=typeof(float) || (args[0].ParameterType!=typeof(string) && args[0].ParameterType!=typeof(int))) continue;
            harmony.Patch(method,prefix:new HarmonyMethod(typeof(EvaanCompatibility),"ObserveOriginalWeight"));
            Logger.LogInfo("Original weight diagnostic hook: "+method);
          }
        } catch(Exception ex) { Logger.LogWarning("Original weight hook: "+ex.Message); }
        Logger.LogInfo("Evaan 0.9.51 automatic mapping ready: runtime mouth and tongue caps, refresh, XML and eye-link hooks installed");
      } catch(Exception ex){Logger.LogError(ex); if(harmony!=null) harmony.UnpatchSelf();}
    }
    void LoadMapping() {
      try {
        string path=Path.Combine(Paths.ConfigPath,"EvaanCompatibility.mapping.txt");
        if(!File.Exists(path)) { Logger.LogError("Missing mapping file: "+path); return; }
        var keys=new System.Collections.Generic.List<string>();
        var values=new System.Collections.Generic.List<string>();
        int lineNo=0;
        foreach(string raw in File.ReadAllLines(path)) {
          lineNo++; string line=raw.Trim(); if(line.Length==0 || line.StartsWith("#")) continue;
          int sep=line.IndexOf('=');
          if(sep<1) { Logger.LogWarning("Invalid mapping line "+lineNo); continue; }
          string key=line.Substring(0,sep).Trim(), value=line.Substring(sep+1).Trim();
          if(value.StartsWith("face.")) value=value.Substring(5);
          if(keys.Contains(key)) { Logger.LogWarning("Duplicate mapping: "+key); continue; }
          keys.Add(key); values.Add(value.Length==0?null:value);
        }
        source=keys.ToArray(); target=values.ToArray();
        Logger.LogInfo("Evaan mapping entries loaded: "+source.Length+" / expected 115");
        if(source.Length!=115) Logger.LogWarning("Mapping count differs from expected 115; no invented aliases added");
      } catch(Exception ex) {Logger.LogWarning("Mapping config: "+ex.Message);}
    }
    static readonly Hashtable mouthLimits = new Hashtable();
    void LoadMouthLimits() {
      try {
        string path=Path.Combine(Paths.ConfigPath,"EvaanCompatibility.mouth_limits.txt");
        if(!File.Exists(path)) File.WriteAllLines(path,new string[]{
          "# Experimental caps in Unity weight units (0-100). Restart Studio and reload scene.",
          "# Runtime caps after KKPE ApplyDirty.",
          "M_o=30","M_Default_op=30","M_odoroki=30","M_bigas=30","M_smile_op=30","M_egao=30","M_lonely_op=30","M_os=30","M_as=30","M_is=30","M_us=30"});
        foreach(string raw in File.ReadAllLines(path)) {
          string line=raw.Trim(); if(line.Length==0 || line.StartsWith("#")) continue;
          int sep=line.IndexOf('='); if(sep<0) continue;
          string key=line.Substring(0,sep).Trim(); if(key.StartsWith("face.")) key=key.Substring(5);
          float cap;
          if(key.StartsWith("M_") && float.TryParse(line.Substring(sep+1).Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out cap) && cap>=0f && cap<=100f) mouthLimits["face."+key]=cap;
        }
      } catch(Exception ex) { mouthLimits.Clear(); Logger.LogWarning("Mouth limits config: "+ex.Message); }
    }
    static float tongueLimit=25f;
    static bool tongueHit, tongueError;
    void LoadTongueLimit() {
      try {
        string path=Path.Combine(Paths.ConfigPath,"EvaanCompatibility.tongue_limits.txt");
        if(!File.Exists(path)) File.WriteAllLines(path,new string[]{"# Maximum weight (0-100); 100 disables cap. Restart Studio.","T_lick2=25"});
        foreach(string raw in File.ReadAllLines(path)) {
          string line=raw.Trim(); int sep=line.IndexOf('='); if(sep<0) continue;
          string key=line.Substring(0,sep).Trim(); float cap;
          if((key=="T_lick2" || key=="tang.T_lick2") && float.TryParse(line.Substring(sep+1).Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out cap) && cap>=0f && cap<=100f) tongueLimit=cap;
        }
      } catch(Exception ex) { Logger.LogWarning("Tongue limit config: "+ex.Message); }
    }
    static void CapTongue(object r) {
      try {
        if(tongueLimit>=100f) return;
        SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(r);
        if(skin==null || skin.sharedMesh==null || skin.name!="o_tang") return;
        int index=skin.sharedMesh.GetBlendShapeIndex("tang.T_lick2");
        if(index<0 || !IsEvaanOwner(r)) return;
        float weight=skin.GetBlendShapeWeight(index);
        if(weight>tongueLimit) {
          skin.SetBlendShapeWeight(index,tongueLimit);
          if(!tongueHit) {tongueHit=true; self.Logger.LogInfo("Evaan runtime tongue cap: tang.T_lick2 "+weight+" -> "+tongueLimit);}
        }
      } catch(Exception ex) {if(!tongueError){tongueError=true;self.Logger.LogWarning("Runtime tongue cap: "+ex.Message);}}
    }
    // Explicit opt-in per renderer and mesh. No change to legacy caps by default.
    sealed class ExpressionProfile { public SkinnedMeshRenderer skin; public Mesh mesh; public bool enabled; public float limit=30f; public float eyeStrength=100f, eyeOffset=0f, eyeClosing=100f, browStrength=100f; public Hashtable eyeRaw=new Hashtable(), eyeOutput=new Hashtable(); public string key; }
    static readonly Hashtable expressionProfiles=new Hashtable();
    static ExpressionProfile Profile(SkinnedMeshRenderer skin,bool create) {
      if(skin==null || skin.sharedMesh==null) return null;
      int id=skin.GetInstanceID(); ExpressionProfile p=expressionProfiles[id] as ExpressionProfile;
      if(p!=null && (p.skin!=skin || p.mesh!=skin.sharedMesh)){expressionProfiles.Remove(id);p=null;}
      if(p==null && create){p=new ExpressionProfile();p.skin=skin;p.mesh=skin.sharedMesh;p.key=CharacterProfiles.Key(skin);LoadExpression(p);expressionProfiles[id]=p;}
      return p;
    }
    static void LoadExpression(ExpressionProfile p){p.enabled=false;p.limit=30f;p.eyeStrength=100f;p.eyeOffset=0f;p.eyeClosing=100f;p.browStrength=100f;float[] extra=CharacterProfiles.Read(p.key,"eye_brow_adjustment",3);if(extra!=null){p.eyeOffset=Mathf.Clamp(extra[0],-100f,100f);p.eyeClosing=Mathf.Clamp(extra[1],0f,300f);p.browStrength=Mathf.Clamp(extra[2],0f,300f);}float[] eye=CharacterProfiles.Read(p.key,"eyes",1);if(eye!=null)p.eyeStrength=Mathf.Clamp(eye[0],0f,300f);float[] v=CharacterProfiles.Read(p.key,"expression",2);if(v!=null){p.enabled=v[0]>0.5f;p.limit=Mathf.Clamp(v[1],0f,100f);}}
    static float ExpressionCap(SkinnedMeshRenderer skin,string name,float legacy) {
      ExpressionProfile p=Profile(skin,true);
      return p!=null && p.enabled && mouthLimits.ContainsKey(name) ? p.limit : legacy;
    }
    bool expressionPanel; Rect expressionRect=new Rect(390,90,360,420); Vector2 expressionScroll;
    readonly System.Collections.Generic.List<SkinnedMeshRenderer> expressionFaces=new System.Collections.Generic.List<SkinnedMeshRenderer>();
    float nextExpressionScan;
    void Update(){
      if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))&&Input.GetKeyDown(KeyCode.F2)){kgDiagnostic=!kgDiagnostic;Logger.LogInfo("KG mouth diagnostic: "+kgDiagnostic);}

      if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)) && (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)) && Input.GetKeyDown(KeyCode.F5)){expressionPanel=!expressionPanel;nextExpressionScan=0f;}
      if(Time.realtimeSinceStartup<nextExpressionScan)return;
      nextExpressionScan=Time.realtimeSinceStartup+1f;expressionFaces.Clear();
      foreach(SkinnedMeshRenderer r in UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>()){
        if(r==null||r.sharedMesh==null||r.name!="cf_O_face"||!IsEvaanSkin(r))continue;
        bool supported=false;foreach(DictionaryEntry e in mouthLimits)if(r.sharedMesh.GetBlendShapeIndex((string)e.Key)>=0){supported=true;break;}
        if(r.sharedMesh.GetBlendShapeIndex("face.E_Default")>=0 || IsKGMesh(r.sharedMesh))supported=true;
        if(supported){expressionFaces.Add(r);ExpressionProfile p=Profile(r,true);string key=CharacterProfiles.Key(r);if(p.key!=key){p.key=key;LoadExpression(p);}}
      }
      ArrayList stale=new ArrayList();foreach(DictionaryEntry e in expressionProfiles){ExpressionProfile p=(ExpressionProfile)e.Value;if(p.skin==null||p.skin.sharedMesh!=p.mesh)stale.Add(e.Key);}foreach(object key in stale)expressionProfiles.Remove(key);
    }
    void OnGUI(){if(!expressionPanel)return;expressionRect.width=Mathf.Min(360,Screen.width);expressionRect.height=Mathf.Min(420,Screen.height);expressionRect.x=Mathf.Clamp(expressionRect.x,0,Mathf.Max(0,Screen.width-expressionRect.width));expressionRect.y=Mathf.Clamp(expressionRect.y,0,Mathf.Max(0,Screen.height-expressionRect.height));expressionRect=GUI.Window(GetInstanceID(),expressionRect,DrawExpressions,"Headmod Compatibility - Expression Control");}
    void DrawExpressions(int id){
      expressionScroll=GUILayout.BeginScrollView(expressionScroll);
      GUILayout.Label("Animation Mode");
      GUILayout.Label("Compatibility (Stable)");
      GUILayout.Label("Mouth, eyelid and eyebrow adjustments. Changes apply on subsequent KKPE animation updates.");
      foreach(SkinnedMeshRenderer r in expressionFaces){if(r==null||r.sharedMesh==null)continue;ExpressionProfile p=Profile(r,true);if(p==null)continue;
        Transform t=r.transform;while(t.parent!=null&&!t.name.StartsWith("chaF_")&&!t.name.StartsWith("chaM_"))t=t.parent;
        GUILayout.Label(t.name+" / "+r.sharedMesh.name);p.enabled=GUILayout.Toggle(p.enabled,"Override mouth expression limit");
        GUILayout.Label("Expression limit: "+Mathf.RoundToInt(p.limit)+"%");p.limit=Mathf.Round(GUILayout.HorizontalSlider(p.limit,0f,100f));
        GUILayout.Label("Eye Expression Strength: "+Mathf.RoundToInt(p.eyeStrength)+"%");p.eyeStrength=Mathf.Round(GUILayout.HorizontalSlider(p.eyeStrength,0f,300f));
        GUILayout.Label("Eye Opening Offset: "+Mathf.RoundToInt(p.eyeOffset)+"%");p.eyeOffset=Mathf.Round(GUILayout.HorizontalSlider(p.eyeOffset,-100f,100f));
        GUILayout.Label("Eye Closing Strength: "+Mathf.RoundToInt(p.eyeClosing)+"%");p.eyeClosing=Mathf.Round(GUILayout.HorizontalSlider(p.eyeClosing,0f,300f));
        GUILayout.Label("Eyebrow Expression Strength: "+Mathf.RoundToInt(p.browStrength)+"%");p.browStrength=Mathf.Round(GUILayout.HorizontalSlider(p.browStrength,0f,300f));
        if(GUILayout.Button("Save expression profile")){CharacterProfiles.Save(p.key,"expression",new float[]{p.enabled?1f:0f,p.limit});CharacterProfiles.Save(p.key,"eyes",new float[]{p.eyeStrength});CharacterProfiles.Save(p.key,"eye_brow_adjustment",new float[]{p.eyeOffset,p.eyeClosing,p.browStrength});}
        if(GUILayout.Button("Load expression profile"))LoadExpression(p);
        if(GUILayout.Button("Delete expression profile")){CharacterProfiles.Delete(p.key,"expression");CharacterProfiles.Delete(p.key,"eyes");CharacterProfiles.Delete(p.key,"eye_brow_adjustment");LoadExpression(p);}
        GUILayout.Label(CharacterProfiles.Status);
        if(GUILayout.Button("Restore configured defaults")){p.enabled=false;p.limit=30f;p.eyeStrength=100f;p.eyeOffset=0f;p.eyeClosing=100f;p.browStrength=100f;}
      }
      if(expressionFaces.Count==0)GUILayout.Label("No supported headmod with configured mouth or eye shapes found.");
      GUILayout.EndScrollView();if(GUILayout.Button("Close"))expressionPanel=false;GUI.DragWindow(new Rect(0,0,expressionRect.width,22));
    }
    static bool eyeError,eyeHit;
    static void BeforeApplyDirty(object __instance) {
      try {
        SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(__instance);
        ExpressionProfile p=Profile(skin,false);if(p==null)return;
        foreach(DictionaryEntry e in p.eyeOutput){int i=(int)e.Key;if(Mathf.Abs(skin.GetBlendShapeWeight(i)-(float)e.Value)<0.001f)skin.SetBlendShapeWeight(i,(float)p.eyeRaw[i]);}
        p.eyeRaw.Clear();p.eyeOutput.Clear();
      }catch(Exception e){if(!eyeError){eyeError=true;self.Logger.LogWarning("Eye strength restore: "+e.Message);}}
    }
    static void ApplyEyeStrength(SkinnedMeshRenderer skin) {
      ExpressionProfile p=Profile(skin,true);if(p==null)return;
      if(p.eyeStrength==100f && p.eyeOffset==0f && p.eyeClosing==100f && p.browStrength==100f)return;
      Mesh m=skin.sharedMesh;int neutral=m.GetBlendShapeIndex("face.E_Default"), close=m.GetBlendShapeIndex("face.E_close");
      bool kg=IsKGMesh(m);if(kg){neutral=m.GetBlendShapeIndex("face.01 adjustment");if(neutral<0)neutral=m.GetBlendShapeIndex("face.01 empty");close=m.GetBlendShapeIndex("face.00 blinking");}
      int brow=m.GetBlendShapeIndex("face.B_Default");
      float gain=p.eyeStrength/100f;
      float closeRaw=close>=0?skin.GetBlendShapeWeight(close):0f;
      for(int i=0;i<m.blendShapeCount;i++){
        string n=m.GetBlendShapeName(i);bool isEye=neutral>=0 && (kg?i<=20 && n.StartsWith("face."):n.StartsWith("face.E_",StringComparison.Ordinal));bool isBrow=brow>=0 && n.StartsWith("face.B_",StringComparison.Ordinal);
        if(!isEye&&!isBrow)continue;
        float raw=skin.GetBlendShapeWeight(i);
        float baseline=(i==neutral||i==brow)?100f:0f;
        float output=Mathf.Clamp(baseline+(raw-baseline)*(isEye?gain:p.browStrength/100f),0f,100f);
        if(close>=0 && i==close){output=Mathf.Clamp(output*p.eyeClosing/100f,0f,100f);output=Mathf.Clamp(output-p.eyeOffset,0f,100f);}
        if(close>=0 && i==neutral && (p.eyeClosing!=100f||p.eyeOffset!=0f)){
          float c=Mathf.Clamp(closeRaw*gain,0f,100f);
          float adjusted=Mathf.Clamp(Mathf.Clamp(c*p.eyeClosing/100f,0f,100f)-p.eyeOffset,0f,100f);
          output=Mathf.Clamp(output+c-adjusted,0f,100f);
        }
        if(Mathf.Abs(raw-output)<0.001f)continue;
        p.eyeRaw[i]=raw;p.eyeOutput[i]=output;skin.SetBlendShapeWeight(i,output);
        if(!eyeHit){eyeHit=true;self.Logger.LogInfo("Eye/brow adjustment applied: "+n+" "+raw+" -> "+output);}
      }
    }

    static readonly Hashtable kgTraceTimes=new Hashtable();
    static void TraceKGMouth(SkinnedMeshRenderer skin){
      if(!kgDiagnostic)return;
      int id=skin.GetInstanceID();float now=Time.realtimeSinceStartup;
      if(kgTraceTimes.ContainsKey(id)&&now-(float)kgTraceTimes[id]<0.5f)return;
      kgTraceTimes[id]=now;System.Text.StringBuilder b=new System.Text.StringBuilder();
      for(int i=0;i<skin.sharedMesh.blendShapeCount;i++){string n=skin.sharedMesh.GetBlendShapeName(i);if(i<28||!n.StartsWith("face."))continue;float w=skin.GetBlendShapeWeight(i);if(Mathf.Abs(w)>0.01f)b.Append(n).Append('=').Append(w.ToString("F3",CultureInfo.InvariantCulture)).Append(' ');}
      self.Logger.LogInfo("KG mouth raw renderer="+id+" "+b.ToString());
    }
    static bool kgDiagnostic;
    static bool mouthHit, mouthError;
    static readonly Hashtable experimentalDirty=new Hashtable();
    static void AfterApplyDirty(object __instance) {
      CapTongue(__instance);
      try {
        IDictionary n=(IDictionary)names.GetValue(__instance);
        if(!IsEvaan(n) || !IsEvaanOwner(__instance)) return;
        SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(__instance);
        if(skin==null || skin.sharedMesh==null) return;
        if(NativeFaceBridge.Mode==2) NativeFaceBridge.CaptureGiddora(skin,experimentalDirty[skin.GetInstanceID()] as Hashtable);
        NativeFaceBridge.TraceEyeWeights(skin,"KKPE raw");
        ApplyEyeStrength(skin);
        NativeFaceBridge.TraceEyeWeights(skin,"KKPE adjusted");
        if(IsKG(n)) TraceKGMouth(skin);
        // Ownership is recorded on actual dirty requests, not every ApplyDirty call.
        foreach(DictionaryEntry pair in mouthLimits) {
          int index=ResolveAnimatorShape(skin,(string)pair.Key);
          if(index<0) continue;
          float weight=skin.GetBlendShapeWeight(index), cap=ExpressionCap(skin,(string)pair.Key,(float)pair.Value);
          if(weight>cap) {
            skin.SetBlendShapeWeight(index,cap);
            if(!mouthHit) {mouthHit=true; self.Logger.LogInfo("Evaan runtime mouth cap: "+pair.Key+" "+weight+" -> "+cap);}
          }
        }
        if(NativeFaceBridge.NativeMode){
          Hashtable pending=experimentalDirty[skin.GetInstanceID()] as Hashtable;
          if(pending!=null){experimentalDirty.Remove(skin.GetInstanceID());foreach(DictionaryEntry item in pending){if(Time.frameCount-(int)item.Value<=2)NativeFaceBridge.CaptureKKPE(skin,(int)item.Key);}}
        }
      } catch(Exception ex) {if(!mouthError){mouthError=true;self.Logger.LogWarning("Runtime mouth cap: "+ex.Message);}}
    }
    static readonly Hashtable kgMap = new Hashtable {
      {"eye_face.f00_def_cl","face.00 blinking"},
      {"eye_face.f00_def_op","face.01 adjustment"},
      {"eye_face.f00_egao_cl","face.02 smile close"},
      {"eye_face.f00_egao_op","face.03 smile"},
      {"eye_face.f00_bisyou_op","face.04 grin"},
      {"eye_face.f00_winkl_op","face.05 wink L"},
      {"eye_face.f00_winkr_op","face.06 wink R"},
      {"eye_face.f00_setunai_op","face.07 sad"},
      {"eye_face.f00_tere_op","face.08 shy"},
      {"eye_face.f00_ikari_op","face.09 angry"},
      {"eye_face.f00_sinken_op","face.10 serious"},
      {"eye_face.f00_tumara_op","face.11 bored"},
      {"eye_face.f00_kurusi_op","face.12 in pain"},
      {"eye_face.f00_keno_op","face.13 disgust"},
      {"eye_face.f00_sian_op","face.14 thoughtful"},
      {"eye_face.f00_naki_op","face.16 crying"},
      {"eye_face.f00_aseri_op","face.17 flustered"},
      {"eye_face.f00_rakutan_op","face.18 upset"},
      {"eye_face.f00_komaru_op","face.19 concerned"},
      {"eye_face.f00_doya_op","face.20 smug"},
      {"kuti_face.f00_def_cl","face.28 empty"},
      {"kuti_face.f00_def_op","face.29 mouthopen"},
      {"kuti_face.f00_egao_op","face.30 smile open"},
      {"kuti_face.f00_bisyou_op","face.30 smile open"},
      {"kuti_face.f00_uresi_cl","face.32 happy close"},
      {"kuti_face.f00_uresi_op","face.33 happy open"},
      {"kuti_face.f00_uresi_s_op","face.34 happy s open"},
      {"kuti_face.f00_uresi_ss_op","face.35 happy ss open"},
      {"kuti_face.f00_doki_cl","face.36 nervous close"},
      {"kuti_face.f00_doki_s_op","face.37 nervous s open"},
      {"kuti_face.f00_doki_s_cl","face.38 nervous s close"},
      {"kuti_face.f00_doki_ss_cl","face.39 nervous ss close"},
      {"kuti_face.f00_doki_ss_op","face.40 nervous ss open"},
      {"kuti_face.f00_ikari_cl","face.41 angry close"},
      {"kuti_face.f00_ikari_op","face.42 angry open"},
      {"kuti_face.f00_ikari02_op","face.43 angry 2 open"},
      {"kuti_face.f00_sinken02_op","face.44 serious open"},
      {"kuti_face.f00_sinken03_cl","face.45 serious close"},
      {"kuti_face.f00_sinken03_op","face.46 serious 2 open"},
      {"kuti_face.f00_keno_op","face.47 disgust"},
      {"kuti_face.f00_sabisi_op","face.48 lonely"},
      {"kuti_face.f00_aseri_op","face.49 flustered"},
      {"kuti_face.f00_human_cl","face.50 grumbling"},
      {"kuti_face.f00_akire_op","face.51 exasperated"},
      {"kuti_face.f00_odoro_op","face.52 surprised"},
      {"kuti_face.f00_odoro_s_op","face.53 surprised s"},
      {"kuti_face.f00_doya_cl","face.54 smug close"},
      {"kuti_face.f00_doya_op","face.55 smug open"},
      {"kuti_face.f00_pero_cl","face.56 pero"},
      {"kuti_face.f00_name_op","face.57 licking"},
      {"kuti_face.f00_kuwae_op","face.58 sucking"},
      {"kuti_face.f00_kisu_op","face.59 kissing"},
      {"kuti_face.f00_a_s_op","face.61 ah s"},
      {"kuti_face.f00_a_l_op","face.62 ah L"},
      {"kuti_face.f00_i_s_op","face.63 e s"},
      {"kuti_face.f00_i_l_op","face.64 e L"},
      {"kuti_face.f00_u_s_op","face.65 u s"},
      {"kuti_face.f00_u_l_op","face.66 u L"},
      {"kuti_face.f00_e_s_op","face.67 eh s"},
      {"kuti_face.f00_e_l_op","face.68 eh L"},
      {"kuti_face.f00_o_s_op","face.69 oh s"},
      {"kuti_face.f00_o_l_op","face.70 oh L"},
      {"kuti_face.f00_n_s_cl","face.71 n close"},
      {"kuti_face.f00_n_l_cl","face.72 n close"},
      {"kuti_face.f00_neko_cl","face.73 neko close"},
      {"kuti_face.f00_neko_op","face.74 neko open"},
      {"kuti_face.f00_san_op","face.75 triangle"},
      {"kuti_face.f00_niko_cl","face.76 distorted smile close"},
      {"kuti_face.f00_niko_op","face.77 distorted smile open"},
      {"kuti_face.f00_mogu_op","face.78 chewing open"},
      {"kuti_face.f00_mogu_cl","face.79 chewing close"},
      {"kuti_face.f00_tabe_op","face.80 eating"}
    };
    // Accept the same custom mouth names used by the native bridge, not only vanilla names.
    static string KGTarget(string name){
      if(name==null)return null;
      string direct=kgMap[name] as string;if(direct!=null)return direct;
      if(name=="face.M_Default")return "face.28 empty";
      if(name=="face.M_Default_op")return "face.29 mouthopen";
      if(name=="face.E_Default")return "face.01 adjustment";
      if(name=="face.E_close")return "face.00 blinking";
      if(name.StartsWith("face.M_") || name.StartsWith("face.E_"))for(int i=0;i<source.Length;i++)if(target[i]!=null && name=="face."+target[i] && kgMap.ContainsKey(source[i]))return (string)kgMap[source[i]];
      return null;
    }
    static bool IsKG(IDictionary n){return n!=null && n.Contains("face.00 blinking") && (n.Contains("face.01 adjustment") || n.Contains("face.01 empty")) && n.Contains("face.28 empty") && n.Contains("face.29 mouthopen");}
    static bool IsKGMesh(Mesh m){return m!=null && m.GetBlendShapeIndex("face.00 blinking")>=0 && m.GetBlendShapeIndex("face.29 mouthopen")>=0;}
    static bool IsEvaan(IDictionary n) {return IsKG(n) || n.Contains("face.E_Default") && n.Contains("face.M_Default") && n.Contains("face.B_Default");}
    static string Map(string name, IDictionary n) {
      if(name==null) return null;
      if(n.Contains(name)) return name;
      if(IsKG(n)){string k=KGTarget(name);if(k=="face.01 adjustment" && !n.Contains(k))k="face.01 empty";return k!=null && n.Contains(k)?k:null;}
      int i=Array.IndexOf(source,name);
      if(i>=0 && target[i]!=null && n.Contains("face."+target[i])) return "face."+target[i];
      return null;
    }
    // Only remove corrections matching our configured aliases. Never clear the entire KKPE dictionary.
    static void UpdateCorrection(string old, IDictionary n, IDictionary c, bool evaan) {
      if(old==null) return;
      int i=Array.IndexOf(source,old);
      if(i<0 && !kgMap.ContainsKey(old) && KGTarget(old)==null) return;
      string alias=i>=0 && target[i]!=null?"face."+target[i]:null;
      string mapped=evaan?Map(old,n):null;
      if(mapped!=null && mapped!=old) c[old]=mapped;
      else if(c.Contains(old) && (object.Equals(c[old],alias)||object.Equals(c[old],KGTarget(old))||(KGTarget(old)=="face.01 adjustment" && object.Equals(c[old],"face.01 empty")))) c.Remove(old);
    }
    static void AfterRefresh(object __instance) {
      try {
        foreach(DictionaryEntry entry in (IDictionary)renderers.GetValue(__instance)) {
          object r=entry.Value; IDictionary n=(IDictionary)names.GetValue(r); IDictionary o=(IDictionary)origins.GetValue(r); IDictionary c=(IDictionary)corrections.GetValue(r);
          if(n==null || o==null || c==null) continue;
          bool evaan=IsEvaan(n) && IsEvaanOwner(r);
          foreach(string old in source) UpdateCorrection(old,n,c,evaan);
          foreach(string old in kgMap.Keys) UpdateCorrection(old,n,c,evaan);
          if(IsKG(n)) foreach(DictionaryEntry origin in o) UpdateCorrection(origin.Value as string,n,c,evaan);
          if(evaan) {
            SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(r);
            for(int i=0;i<source.Length;i++) if(target[i]!=null && Map(source[i],n)==null) ReportOnce(skin.GetInstanceID()+":"+skin.sharedMesh.GetInstanceID()+":"+source[i],"Missing blendshape: "+source[i]+" -> face."+target[i]);
          }
          if(evaan) self.Logger.LogInfo("Automatic Evaan refresh: origin="+o.Count+", corrections="+c.Count);
        }
      } catch(Exception ex){self.Logger.LogError(ex);}
    }
    static bool ReadGroup(object __0, XmlNode __1, ref object __result) {
      try {
        object r=groupRenderer.GetValue(__0,null); if(r==null) return true;
        IDictionary n=(IDictionary)names.GetValue(r); if(!IsEvaan(n) || !IsEvaanOwner(r)) return true;
        IDictionary o=(IDictionary)origins.GetValue(r);
        SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(r); if(skin==null || skin.sharedMesh==null) return true;
        int count=int.Parse(__1.Attributes["valueCount"].Value,CultureInfo.InvariantCulture);
        if(count<0 || count>4096) return true;
        // Only translate explicitly named standard face tracks; never guess an unnamed track.
        bool standard=false;
        for(int i=0;i<count;i++){XmlAttribute a=__1.Attributes["name"+i]; if(a!=null && (Array.IndexOf(source,a.Value)>=0 || (IsKG(n) && KGTarget(a.Value)!=null))){standard=true;break;}}
        if(!standard) return true;
        // When original indices exist, preserve their coordinate system for KKPE's setter.
        bool useOrigin=o.Count>0;
        int length=skin.sharedMesh.blendShapeCount;
        if(useOrigin){length=0;foreach(DictionaryEntry pair in o) length=Math.Max(length,(int)pair.Key+1); if(length>4096) return true;}
        float[] result=new float[length];
        for(int i=0;i<count;i++) {
          XmlAttribute a=__1.Attributes["name"+i]; XmlAttribute v=__1.Attributes["value"+i]; if(a==null || v==null) continue;
          string mapped=Map(a.Value,n); if(mapped==null) continue;
          int index=-1;
          if(useOrigin){foreach(DictionaryEntry pair in o) if(object.Equals(pair.Value,a.Value)){index=(int)pair.Key;break;}}
          else index=(int)n[mapped];
          if(index>=0 && index<length) result[index]=XmlConvert.ToSingle(v.Value);
        }
        __result=result; return false;
      } catch(Exception ex){self.Logger.LogError(ex);return true;}
    }
    static string CustomEye(string name) {
      if(name==null) return null;
      int dot=name.IndexOf('.'); if(dot<0) return null;
      string suffix=name.Substring(dot+1);
      return suffix.StartsWith("E_") ? suffix : null;
    }
    static string EyeLinkKey(string name, IDictionary n) {
      if(!IsKG(n)) return CustomEye(name);
      string mapped=Map(name,n); if(mapped==null)return null;
      for(int i=0;i<source.Length;i++) if(source[i].StartsWith("eye_face.") && target[i]!=null && target[i].StartsWith("E_") && (object.Equals(kgMap[source[i]],mapped)||(mapped=="face.01 empty" && object.Equals(kgMap[source[i]],"face.01 adjustment")))) return target[i];
      return null;
    }
    static bool CreateKeys(object __instance) {
      if(!IsEvaanOwner(__instance)) return true;
      IList list=(IList)blendNames.GetValue(__instance);
      IDictionary shapeNames=(IDictionary)names.GetValue(__instance);
      bool custom=false; foreach(string n in list) if(EyeLinkKey(n,shapeNames)!=null){custom=true;break;}
      if(!custom) return true;
      IDictionary keys=(IDictionary)linkKeys.GetValue(__instance); IList slots=(IList)linkList.GetValue(__instance);
      keys.Clear(); slots.Clear();
      for(int i=0;i<list.Count;i++){string key=EyeLinkKey((string)list[i],shapeNames); slots.Add(key); if(key!=null && !keys.Contains(key)) keys.Add(key,i);}
      self.Logger.LogInfo("Evaan custom link keys: "+keys.Count); return false;
    }
    static void ObserveOriginalWeight(object __instance, MethodBase __originalMethod, object[] __args) {
      if(!NativeFaceBridge.NativeMode) return;
      try {
        IDictionary n=(IDictionary)names.GetValue(__instance);
        if(n==null || !IsEvaan(n) || !IsEvaanOwner(__instance)) return;
        SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(__instance);
        if(skin==null) return;
        string raw=__args[0] as string;
        if(raw==null && __args[0] is int) { IDictionary o=(IDictionary)origins.GetValue(__instance); int index=(int)__args[0]; if(o!=null && o.Contains(index)) raw=o[index] as string; }
        string mapped=raw==null?null:Map(raw,n);
        NativeFaceBridge.ObserveOriginal(skin,__originalMethod,raw,mapped,(float)__args[1]);
      } catch(Exception ex) { ReportOnce("original-weight-error",ex.Message); }
    }
    static void BeforeDirty(object __instance,int __0,bool __1) {
      if(__1) return;
      try {
        IDictionary n=(IDictionary)names.GetValue(__instance);
        IDictionary o=(IDictionary)origins.GetValue(__instance);
        IDictionary c=(IDictionary)corrections.GetValue(__instance);
        if(n==null || o==null || c==null) return;
        SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(__instance);
        if(skin!=null) kkpeFrames[skin.GetInstanceID()]=Time.frameCount;
        if(skin!=null && NativeFaceBridge.NativeMode) MarkChannel(skin,o.Contains(__0)?o[__0] as string:"",n);
        if(NativeFaceBridge.NativeMode && skin!=null && IsEvaan(n) && IsEvaanOwner(__instance) && o.Contains(__0)){
          string mapped=Map(o[__0] as string,n);
          if(mapped!=null && n.Contains(mapped)){if(experimentalDirty.Count>4096)experimentalDirty.Clear();int id=skin.GetInstanceID();Hashtable pending=experimentalDirty[id] as Hashtable;if(pending==null){pending=new Hashtable();experimentalDirty[id]=pending;}pending[(int)n[mapped]]=Time.frameCount;}
        }
        if(!o.Contains(__0)) return;
        UpdateCorrection(o[__0] as string,n,c,IsEvaan(n) && IsEvaanOwner(__instance));
        if(kgDiagnostic && IsKG(n) && IsEvaanOwner(__instance)){
          string raw=o[__0] as string;string mapped=Map(raw,n);
          if(mapped!=null && (int)n[mapped]>=28){string key="dirty:"+mapped;float now=Time.realtimeSinceStartup;if(!kgTraceTimes.ContainsKey(key)||now-(float)kgTraceTimes[key]>=0.5f){kgTraceTimes[key]=now;self.Logger.LogInfo("KG mouth dirty: "+raw+" -> "+mapped+" index="+__0);}}
        }
      } catch(Exception ex) { if(!logged){logged=true;self.Logger.LogWarning("Automatic mapping: "+ex.Message);} }
    }
    static bool Link(object __instance,float __0,int __1,bool __2) {
      IDictionary n=(IDictionary)names.GetValue(__instance);
      if(!IsEvaanOwner(__instance) || !IsEvaan(n)) return true;
      if(__1<0) return false;
      string mapped=(string)getName.Invoke(__instance,new object[]{__1});
      if(mapped==null) return false;
      string suffix=EyeLinkKey(mapped,n); if(suffix==null) return false;
      foreach(object r in (IEnumerable)linked.GetValue(__instance)) {
        IDictionary rn=(IDictionary)names.GetValue(r); SkinnedMeshRenderer skin=(SkinnedMeshRenderer)meshRenderer.GetValue(r); if(skin==null) continue;
        foreach(string prefix in new string[]{"eye_r.","eye_l."}) {string key=prefix+suffix;if(rn.Contains(key)){if(__2) nonDirty.Invoke(r,new object[]{key});else setByName.Invoke(r,new object[]{key,__0});}}
      }
      return false;
    }
    internal static int ResolveAnimatorShape(SkinnedMeshRenderer skin, string name) {
      if(skin==null || skin.sharedMesh==null) return -1;
      Mesh m=skin.sharedMesh;
      int exact=m.GetBlendShapeIndex(name);
      if(exact>=0) return exact;
      if(!IsEvaanSkin(skin)) return -1;
      if(IsKGMesh(m)){string k=KGTarget(name);if(k=="face.01 adjustment" && m.GetBlendShapeIndex(k)<0)k="face.01 empty";return k==null?-1:m.GetBlendShapeIndex(k);}
      int i=Array.IndexOf(source,name);
      return i>=0 && target[i]!=null ? m.GetBlendShapeIndex("face."+target[i]) : -1;
    }
    internal static float AnimatorWeight(SkinnedMeshRenderer skin,int index,float weight) {
      if(!IsEvaanSkin(skin)) return weight;
      string name=skin.sharedMesh.GetBlendShapeName(index);
      return mouthLimits.ContainsKey(name) ? Mathf.Min(weight,ExpressionCap(skin,name,(float)mouthLimits[name])) : weight;
    }
    void OnDestroy(){if(harmony!=null) harmony.UnpatchSelf();}
}
