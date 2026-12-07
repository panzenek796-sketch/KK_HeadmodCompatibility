using System;
using System.Collections;
using System.Reflection;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("local.evaan.nativebridge", "Evaan Automatic Timeline Bridge", "0.7.9")]
[BepInDependency("local.evaan.kkpe.compat")]
public sealed class NativeFaceBridge : BaseUnityPlugin {
    static NativeFaceBridge self;
    Harmony harmony;
    static int depth;
    static readonly Hashtable samples=new Hashtable(), reported=new Hashtable(), patterns=new Hashtable();
    static bool bridgeEnabled, approximate, nativeMode;
    static float noticeUntil;
    internal static int Mode { get; private set; }
    internal static bool NativeMode { get { return nativeMode; } }
    internal static string ModeName { get { return Mode==2?"Native Override":Mode==1?"Native Hybrid":"Compatibility"; } }
    internal static void SetMode(int value) { Mode=0; nativeMode=false; }
    sealed class Sample { public Component owner; public float mouth=-1, eyes=-1, browOpen=-1; public int mp=-1, ep=-1, bp=-1; public int mouthFrame=-100, eyesFrame=-100, browFrame=-100; public int meshId; public int frame=-100; public SkinnedMeshRenderer renderer; }
    static void Note(string key,string msg) { if(reported.ContainsKey(key)) return; if(reported.Count>4096) reported.Clear(); reported[key]=true; self.Logger.LogInfo(msg); }
    void Awake() {
        self=this;
        bridgeEnabled=Config.Bind<bool>("Automatic","Enabled",true,"Apply supported native Timeline channels.").Value;
        Mode=0; nativeMode=false; Logger.LogInfo("Animation mode: Compatibility (startup)");
        approximate=Config.Bind<bool>("Automatic","DefaultOpeningFallback",true,"Approximate default open/closed shapes when no verified pattern mapping exists.").Value;
        string path=Path.Combine(Paths.ConfigPath,"EvaanCompatibility.native_patterns.txt");
        if(File.Exists(path)) foreach(string raw in File.ReadAllLines(path)) { string line=raw.Trim(); if(line.Length==0||line.StartsWith("#"))continue; int i=line.IndexOf('='); if(i>0) patterns[line.Substring(0,i).Trim()]=line.Substring(i+1).Trim(); }
        harmony=new Harmony("local.evaan.nativebridge");
        Type timeline=AccessTools.TypeByName("Timeline.Timeline"), cha=AccessTools.TypeByName("ChaControl");
        int scopes=0, hooks=0;
        if(timeline!=null) foreach(MethodInfo m in timeline.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static)) {
            if(m.Name!="Interpolate" || m.IsAbstract || m.ContainsGenericParameters)continue;
            try { harmony.Patch(m,prefix:new HarmonyMethod(typeof(NativeFaceBridge),"Enter"),finalizer:new HarmonyMethod(typeof(NativeFaceBridge),"Exit")); scopes++; Logger.LogInfo("Timeline scope: "+m); } catch(Exception e){Logger.LogWarning(e.Message);}
        }
        if(cha!=null) foreach(MethodInfo candidate in cha.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)) {
            string name=candidate.Name.ToLowerInvariant();if(name.Contains("mouth")||name.Contains("eyes")||name.Contains("eyebrow"))Logger.LogInfo("Native candidate: "+candidate);
        }
        if(cha!=null) foreach(MethodInfo m in cha.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)) {
            string n=m.Name; if(n!="ChangeMouthOpenMax"&&n!="ChangeEyebrowOpenMax"&&n!="ChangeMouthOpen"&&n!="ChangeEyesOpen"&&n!="ChangeEyesOpenMax"&&n!="ChangeMouthPtn"&&n!="ChangeEyesPtn"&&n!="ChangeEyebrowPtn"&&n!="ChangeEyebrowsPtn")continue;
            ParameterInfo[] p=m.GetParameters(); if(m.IsAbstract||m.ContainsGenericParameters||p.Length==0)continue;
            if((n.EndsWith("Open")||n.EndsWith("OpenMax")) ? p[0].ParameterType!=typeof(float) : p[0].ParameterType!=typeof(int))continue;
            try { harmony.Patch(m,postfix:new HarmonyMethod(typeof(NativeFaceBridge),"Capture")); hooks++; Logger.LogInfo("Native hook: "+m); }catch(Exception e){Logger.LogWarning(e.Message);}
        }
        if(cha!=null) foreach(MethodInfo m in cha.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)) {
            string n=m.Name;
            if(n!="ChangeEyesOpen"&&n!="ChangeEyesOpenMax"&&n!="ChangeEyesBlinkFlag"&&n!="ChangeEyesPtn"&&n!="ChangeEyesPtnDefault")continue;
            if(m.IsAbstract||m.ContainsGenericParameters)continue;
            try { harmony.Patch(m,postfix:new HarmonyMethod(typeof(NativeFaceBridge),"TraceNative"));Logger.LogInfo("EyeTrace hook: "+m); }catch(Exception e){Logger.LogWarning("EyeTrace hook failed: "+m+" "+e.Message);}
        }
        if(cha!=null)foreach(MethodInfo m in cha.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)){
            if(m.Name!="ChangeLookEyesTarget"&&m.Name!="ChangeLookEyesPtn")continue;
            try{harmony.Patch(m,postfix:new HarmonyMethod(typeof(NativeFaceBridge),"ObserveLook"));Logger.LogInfo("Look diagnostic hook: "+m);}catch(Exception e){Logger.LogWarning(e.Message);}
        }
        Logger.LogInfo("Automatic bridge 0.7.9 scopes="+scopes+" native hooks="+hooks+" pattern entries="+patterns.Count);
        if(scopes==0||hooks==0)Logger.LogWarning("Automatic bridge unavailable: no matching runtime hooks");
    }
    static bool eyeTrace;
    static readonly Hashtable traceTimes=new Hashtable();
    static bool TraceDue(string key) {
        if(!eyeTrace||self==null)return false;
        float now=Time.realtimeSinceStartup; object last=traceTimes[key];
        if(last!=null && now-(float)last<0.2f)return false;
        if(traceTimes.Count>2048)traceTimes.Clear(); traceTimes[key]=now; return true;
    }
    string trackNotice=""; float trackNoticeUntil;
    void TrackNotice(string message){trackNotice=message;trackNoticeUntil=Time.realtimeSinceStartup+5f;}
    void OnGUI(){if(Time.realtimeSinceStartup<trackNoticeUntil) GUI.Box(new Rect(Mathf.Max(0,Screen.width/2-220),60,440,35),trackNotice);if(Time.realtimeSinceStartup<noticeUntil) GUI.Box(new Rect(Mathf.Max(0,Screen.width/2-160),20,320,35),ModeName+" active");}
    void Update(){
        if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)) && (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)) && Input.GetKeyDown(KeyCode.F12)) DumpTracks();

        if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)) && (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)) && Input.GetKeyDown(KeyCode.F4)){
            eyeTrace=!eyeTrace;traceTimes.Clear();Logger.LogInfo("EyeTrace "+(eyeTrace?"ON":"OFF"));
        }
    }
    static object Member(object o,string name){
        if(o==null)return null;
        for(Type t=o.GetType();t!=null;t=t.BaseType){
            BindingFlags f=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly;
            FieldInfo field=t.GetField(name,f);if(field!=null)return field.GetValue(o);
            PropertyInfo prop=t.GetProperty(name,f);if(prop!=null&&prop.GetIndexParameters().Length==0)return prop.GetValue(o,null);
        }return null;
    }
    static string Describe(object o,int depthLeft){
        if(o==null)return "null";
        if(depthLeft<=0||o is string||o.GetType().IsPrimitive||o.GetType().IsEnum)return o.ToString();
        if(o is Vector3){Vector3 v3=(Vector3)o;return string.Format(System.Globalization.CultureInfo.InvariantCulture,"({0:F8}, {1:F8}, {2:F8})",v3.x,v3.y,v3.z);}
        IEnumerable en=o as IEnumerable;
        if(en!=null){string result=o.GetType().Name+" [";int count=0;foreach(object item in en){if(count++>=100){result+=" ...";break;}result+=Describe(item,depthLeft-1)+"; ";}return result+"]";}
        object key=Member(o,"Key"),value=Member(o,"Value");if(key!=null)return Describe(key,depthLeft-1)+"="+Describe(value,depthLeft-1);
        object v=Member(o,"value");if(v!=null&&!object.ReferenceEquals(v,o))return o.GetType().Name+":"+Describe(v,depthLeft-1);
        return o.GetType().FullName+":"+o.ToString();
    }
    static void DumpFields(StreamWriter w,object obj,string path,int depth){
        if(obj==null||depth<0)return;
        Transform tr=obj as Transform;
        if(tr!=null){string hierarchy=tr.name;Transform parent=tr.parent;while(parent!=null){hierarchy=parent.name+"/"+hierarchy;parent=parent.parent;}w.WriteLine("  Detail "+path+" transform="+hierarchy+" instance="+tr.GetInstanceID());return;}
        Component component=obj as Component;
        if(component!=null){DumpFields(w,component.transform,path+".transform",0);return;}
        Type type=obj.GetType();
        if(obj is string||type.IsPrimitive||type.IsEnum||obj is Vector3){w.WriteLine("  Detail "+path+" = "+Describe(obj,2));return;}
        if(depth==0)return;
        for(Type t=type;t!=null;t=t.BaseType){
            foreach(FieldInfo field in t.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly)){
                try{object value=field.GetValue(obj);string name=path+"."+field.Name;w.WriteLine("  Field "+name+" type="+field.FieldType.FullName+" null="+(value==null));if(!object.ReferenceEquals(value,obj))DumpFields(w,value,name,depth-1);}catch(Exception e){w.WriteLine("  Field error "+field.Name+": "+e.Message);}
            }
        }
    }
    void DumpTracks(){
        try{
            Type t=AccessTools.TypeByName("Timeline.Timeline");if(t==null){throw new InvalidOperationException("Timeline type missing");}
            BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
            MethodInfo method=null, boolMethod=null;
            foreach(MethodInfo m in t.GetMethods(flags)){
                if(m.Name!="GetAllInterpolables"||m.ContainsGenericParameters)continue;
                ParameterInfo[] p=m.GetParameters();
                if(p.Length==0)method=m;
                else if(p.Length==1&&p[0].ParameterType==typeof(bool))boolMethod=m;
            }
            if(method==null)method=boolMethod;
            if(method==null)throw new MissingMethodException("GetAllInterpolables() or (bool)");
            object instance=null;if(!method.IsStatic){foreach(UnityEngine.Object obj in UnityEngine.Object.FindObjectsOfType(t)){instance=obj;break;}if(instance==null)throw new InvalidOperationException("No Timeline instance");}
            IEnumerable tracks;
            if(method.GetParameters().Length==0)tracks=method.Invoke(instance,null) as IEnumerable;
            else {
                ArrayList combined=new ArrayList();
                foreach(bool flag in new bool[]{false,true}){
                    IEnumerable result=method.Invoke(instance,new object[]{flag}) as IEnumerable;
                    if(result==null)continue;
                    foreach(object item in result)if(!combined.Contains(item))combined.Add(item);
                }
                tracks=combined;
            }
            if(tracks==null)throw new InvalidOperationException("Track result not enumerable");
            string path=Path.Combine(Paths.ConfigPath,"HeadmodCompatibility.Tracks."+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+".txt");
            int count=0;using(StreamWriter w=new StreamWriter(path)){
                w.WriteLine("Method: "+method+" mode="+ModeName+" frame="+Time.frameCount);
                foreach(object item in tracks){if(count>=2000){w.WriteLine("Track limit reached");break;}count++;try{
                    object track=item;if(Member(track,"keyframes")==null&&Member(track,"Value")!=null)track=Member(track,"Value");
                    object owner=Member(track,"owner"),id=Member(track,"id"),oci=Member(track,"oci"),parameter=Member(track,"parameter"),keys=Member(track,"keyframes");
                    w.WriteLine("Track "+count+" type="+track.GetType().FullName+" owner="+Describe(owner,1)+" id="+Describe(id,1)+" oci="+Describe(oci,1)+" parameter="+Describe(parameter,2));
                    object guide=Member(oci,"guideObject");w.WriteLine("Object guide="+Describe(guide,1)+" objectInfo="+Describe(Member(oci,"objectInfo"),1));
                    if(object.Equals(owner,"KKPE")&&(object.Equals(id,"bonePos")||object.Equals(id,"boneScale")||object.Equals(id,"boneRot"))){
                        DumpFields(w,parameter,"parameter",3);
                        DumpFields(w,Member(oci,"charInfo"),"oci.charInfo",1);
                        DumpFields(w,Member(guide,"transformTarget"),"guide.transformTarget",1);
                        object info=Member(oci,"objectInfo");w.WriteLine("  Object key="+Describe(Member(info,"dicKey"),1));
                    }
                    IEnumerable frames=keys as IEnumerable;int n=0;if(frames!=null)foreach(object k in frames){if(n<3)w.WriteLine("  Key "+n+": "+Describe(k,5));n++;}w.WriteLine("  Key count="+n);
                    if(count==1)foreach(MemberInfo member in track.GetType().GetMembers(flags))w.WriteLine("  Member: "+member.MemberType+" "+member.Name);
                }catch(Exception e){w.WriteLine("Track error: "+e);}}
            }Logger.LogInfo("Track dump complete: "+count+" tracks; "+path);TrackNotice("Track report saved: "+count+" tracks");
        }catch(Exception e){Logger.LogWarning("Track dump failed: "+e);TrackNotice("Track report failed - see LogOutput.log");}
    }
    static void TraceNative(object __instance,MethodBase __originalMethod,object[] __args){
        if(!eyeTrace)return;
        try { Component c=__instance as Component;if(c==null)return;
            string key=c.GetInstanceID()+":"+__originalMethod.ToString()+":"+(depth>0);
            if(!TraceDue(key))return;
            string args="";foreach(object a in __args)args+=(args.Length==0?"":", ")+(a==null?"null":a.ToString());
            self.Logger.LogInfo("EyeTrace native frame="+Time.frameCount+" owner="+c.GetInstanceID()+" timeline="+(depth>0)+" method="+__originalMethod+" args="+args);
        }catch(Exception e){Note("eyetrace-native-error",e.Message);}
    }
    internal static void TraceEyeWeights(SkinnedMeshRenderer r,string stage){
        if(!eyeTrace||r==null||r.sharedMesh==null)return;
        try { if(!TraceDue(r.GetInstanceID()+":"+stage))return;
            string values="";Mesh m=r.sharedMesh;
            for(int i=0;i<m.blendShapeCount;i++){string n=m.GetBlendShapeName(i);if(!n.StartsWith("face.E_",StringComparison.Ordinal))continue;float w=r.GetBlendShapeWeight(i);if(Mathf.Abs(w)>0.01f||n=="face.E_close"||n=="face.E_Default")values+=" "+n+"="+w.ToString("F2",System.Globalization.CultureInfo.InvariantCulture);}
            self.Logger.LogInfo("EyeTrace "+stage+" frame="+Time.frameCount+" renderer="+r.GetInstanceID()+" family="+EvaanCompatibility.DetectedFamily(r)+values);
        }catch(Exception e){Note("eyetrace-weight-error",e.Message);}
    }
    static int scopeCalls, insideCalls, outsideCalls, writes, kkpeReads, kkpeWrites, lookCalls;
    sealed class KKSample { public SkinnedMeshRenderer renderer; public Mesh mesh; public int frame; public Hashtable weights=new Hashtable(); }
    static readonly Hashtable kkpeSamples=new Hashtable();
    internal static void CaptureKKPE(SkinnedMeshRenderer r, int index){
        if(!nativeMode||!bridgeEnabled||r==null||r.sharedMesh==null||index<0||index>=r.sharedMesh.blendShapeCount)return;
        int id=r.GetInstanceID(); KKSample s=kkpeSamples[id] as KKSample;
        if(s==null||s.mesh!=r.sharedMesh||s.frame!=Time.frameCount){s=new KKSample();s.renderer=r;s.mesh=r.sharedMesh;s.frame=Time.frameCount;kkpeSamples[id]=s;}
        s.weights[index]=r.GetBlendShapeWeight(index);kkpeReads++;
    }
    // Experimental: translate only verified default open/closed pairs, not arbitrary expressions.
    sealed class GiddoraSample { public SkinnedMeshRenderer renderer; public Mesh mesh; public int eyeFrame=-100, mouthFrame=-100; public float eyes, mouth; }
    static readonly Hashtable giddoraSamples=new Hashtable();
    internal static void CaptureGiddora(SkinnedMeshRenderer r, IDictionary pending){
        if(Mode!=2||!bridgeEnabled||r==null||r.sharedMesh==null||pending==null)return;
        int id=r.GetInstanceID(); GiddoraSample s=giddoraSamples[id] as GiddoraSample;
        if(s==null||s.mesh!=r.sharedMesh){s=new GiddoraSample();s.renderer=r;s.mesh=r.sharedMesh;giddoraSamples[id]=s;}
        CapturePair(r,pending,"face.E_close","face.E_Default",s,true);
        CapturePair(r,pending,"face.M_Default","face.M_Default_op",s,false);
    }
    static void CapturePair(SkinnedMeshRenderer r,IDictionary pending,string closed,string opened,GiddoraSample s,bool eyes){
        int a=EvaanCompatibility.ResolveAnimatorShape(r,closed), b=EvaanCompatibility.ResolveAnimatorShape(r,opened);
        if(a<0||b<0||!pending.Contains(a)||!pending.Contains(b))return;
        if(Time.frameCount-(int)pending[a]>2||Time.frameCount-(int)pending[b]>2)return;
        float x=r.GetBlendShapeWeight(a),y=r.GetBlendShapeWeight(b),sum=x+y;
        if(float.IsNaN(sum)||float.IsInfinity(sum)||x<0||y<0||sum<1f)return;
        if(eyes){s.eyes=Mathf.Clamp01(y/sum);s.eyeFrame=Time.frameCount;}else{s.mouth=Mathf.Clamp01(y/sum);s.mouthFrame=Time.frameCount;}
    }
    static bool NativeOpen(Component owner,bool eyes,float value){
        string name=eyes?"ChangeEyesOpenMax":"ChangeMouthOpenMax";
        MethodInfo m=owner.GetType().GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,null,new Type[]{typeof(float)},null);
        if(m==null){Note("giddora-missing:"+name,"Giddora Override unavailable: "+name+"(float)");return false;}
        m.Invoke(owner,new object[]{value});return true;
    }
    void ApplyGiddora(){
        if(Mode!=2||!bridgeEnabled)return;
        ArrayList dead=new ArrayList(); Type cha=AccessTools.TypeByName("ChaControl");if(cha==null)return;
        foreach(DictionaryEntry e in giddoraSamples){GiddoraSample s=(GiddoraSample)e.Value;SkinnedMeshRenderer r=s.renderer;
            if(r==null||r.sharedMesh!=s.mesh||Time.frameCount-Math.Max(s.eyeFrame,s.mouthFrame)>2){dead.Add(e.Key);continue;}
            if(StudioFaceAnimator.ManualOwns(r))continue;
            try{Component owner=null;for(Transform t=r.transform;t!=null;t=t.parent){owner=t.gameObject.GetComponent(cha);if(owner!=null)break;}if(owner==null)continue;
                Sample native=samples[owner.GetInstanceID()] as Sample;
                if(Time.frameCount-s.eyeFrame<=2&&(native==null||Time.frameCount-native.eyesFrame>2)&&NativeOpen(owner,true,s.eyes)){writes++;Note("giddora-eye:"+e.Key,"Giddora Override native eyes value="+s.eyes);}
                if(Time.frameCount-s.mouthFrame<=2&&(native==null||Time.frameCount-native.mouthFrame>2)&&NativeOpen(owner,false,s.mouth)){writes++;Note("giddora-mouth:"+e.Key,"Giddora Override native mouth value="+s.mouth);}
            }catch(Exception ex){Note("giddora-error:"+e.Key,"Giddora Override failed: "+ex);}
        }foreach(object k in dead)giddoraSamples.Remove(k);
    }
    void ReplayKKPE(){
        if(!nativeMode||!bridgeEnabled)return;
        ArrayList dead=new ArrayList();
        foreach(DictionaryEntry entry in kkpeSamples){KKSample s=(KKSample)entry.Value;SkinnedMeshRenderer r=s.renderer;
            if(r==null||r.sharedMesh!=s.mesh||Time.frameCount-s.frame>2){dead.Add(entry.Key);continue;}
            if(Mode!=2||StudioFaceAnimator.ManualOwns(r))continue;
            foreach(DictionaryEntry w in s.weights){int i=(int)w.Key;float v=(float)w.Value;if(i>=0&&i<s.mesh.blendShapeCount){r.SetBlendShapeWeight(i,v);kkpeWrites++;}}
        }foreach(object k in dead)kkpeSamples.Remove(k);
    }
    static void ObserveLook(MethodBase __originalMethod){if(nativeMode){lookCalls++;Note("look:"+__originalMethod,"Native look observed "+__originalMethod+" insideTimeline="+(depth>0));}}

    static int originalInside, originalOutside, originalMapped;
    internal static void ObserveOriginal(SkinnedMeshRenderer r, MethodBase method, string raw, string mapped, float value) {
        if(!nativeMode||self==null)return;
        if(depth>0)originalInside++;else originalOutside++;
        if(mapped!=null)originalMapped++;
        Note("original:"+method+":"+raw+":"+(depth>0),"Original weight renderer="+r.GetInstanceID()+" method="+method+" timeline="+(depth>0)+" raw="+raw+" mapped="+mapped+" value="+value);
    }
    static float nextReport;
    static void Enter(){depth++;if(nativeMode)scopeCalls++;}
    void ReportExperimental(){
        if(!nativeMode||Time.realtimeSinceStartup<nextReport)return;
        nextReport=Time.realtimeSinceStartup+3f;
        Logger.LogInfo("Native diagnostic: mode="+ModeName+" scope="+scopeCalls+" inside="+insideCalls+" outside="+outsideCalls+" writes="+writes+" owners="+samples.Count+" kkpeReads="+kkpeReads+" kkpeWrites="+kkpeWrites+" lookCalls="+lookCalls+" originalInside="+originalInside+" originalOutside="+originalOutside+" originalMapped="+originalMapped);
        scopeCalls=insideCalls=outsideCalls=writes=kkpeReads=kkpeWrites=lookCalls=originalInside=originalOutside=originalMapped=0;
    }
    static Exception Exit(Exception __exception){depth=Math.Max(0,depth-1);return __exception;}
    static void Capture(object __instance,MethodBase __originalMethod,object[] __args){
        if(nativeMode){if(depth==0)outsideCalls++;else insideCalls++;Note("call:"+__originalMethod+":"+(depth>0),"Native observed "+__originalMethod+" insideTimeline="+(depth>0));}
        if(depth==0||!bridgeEnabled)return;
        try { Component c=__instance as Component; if(c==null||__args.Length==0)return;
            int id=c.GetInstanceID(); Sample s=samples[id] as Sample; if(s==null||s.owner!=c){s=new Sample();s.owner=c;samples[id]=s;}
            string n=__originalMethod.Name; if(n.EndsWith("OpenMax")&&!nativeMode)return; s.frame=Time.frameCount; object v=__args[0];
            if(v is float){float f=(float)v;if(float.IsNaN(f)||float.IsInfinity(f)||f<0||f>1)return;if(n=="ChangeMouthOpen"||n=="ChangeMouthOpenMax"){s.mouth=f;s.mouthFrame=Time.frameCount;}else if(n=="ChangeEyebrowOpenMax"){s.browOpen=f;s.browFrame=Time.frameCount;}else{s.eyes=f;s.eyesFrame=Time.frameCount;}}
            else if(v is int){int i=(int)v;if(n=="ChangeMouthPtn"){s.mp=i;s.mouthFrame=Time.frameCount;}else if(n=="ChangeEyesPtn"){s.ep=i;s.eyesFrame=Time.frameCount;}else{s.bp=i;s.browFrame=Time.frameCount;}}
            Note(id+":"+n,"Timeline captured "+n+" owner="+id+" value="+v);
        }catch(Exception e){Note("captureerror","Capture failed: "+e);}
    }
    static int Shape(SkinnedMeshRenderer r,string name){int i=EvaanCompatibility.ResolveAnimatorShape(r,name);if(i<0)Note(r.sharedMesh.GetInstanceID()+":"+name,"Missing native target: "+name);return i;}
    static void Set(SkinnedMeshRenderer r,int i,float v){if(i>=0){r.SetBlendShapeWeight(i,EvaanCompatibility.AnimatorWeight(r,i,v));if(nativeMode)writes++;}}
    static void Channel(SkinnedMeshRenderer r,string channel,int pattern,float open,string closed,string opened){
        if(open<0&&pattern<0)return;
        string mapping=patterns[channel+"."+pattern] as string;
        if(mapping==null){if(pattern>=0)Note(channel+pattern,"Unmapped native pattern: "+channel+"."+pattern);if(!approximate||open<0||closed==null)return;mapping=closed+"|"+opened;}
        string[] a=mapping.Split('|'); int x=Shape(r,a[0]); int y=a.Length==2?Shape(r,a[1]):-1;
        if(x<0||(a.Length==2&&y<0))return;
        if(a.Length==1){Set(r,x,100);if(nativeMode)Note("applied:"+r.GetInstanceID()+":"+channel,"Native applied "+channel+" renderer="+r.GetInstanceID());return;}
        if(open<0)return; Set(r,x,100*(1-open));Set(r,y,100*open);if(nativeMode)Note("applied:"+r.GetInstanceID()+":"+channel,"Native applied "+channel+" renderer="+r.GetInstanceID());
    }
    static bool Supported(SkinnedMeshRenderer r){return EvaanCompatibility.IsEvaanSkin(r) && (nativeMode || (!EvaanCompatibility.DetectedFamily(r).StartsWith("NASCA") && !EvaanCompatibility.DetectedFamily(r).StartsWith("KG ")));}
    void LateUpdate(){
        ReportExperimental();
        // Diagnostic build: do not replay already corrected weights.
        if(!bridgeEnabled)return; ArrayList dead=new ArrayList();
        foreach(DictionaryEntry entry in samples){Sample s=(Sample)entry.Value;if(s.owner==null){dead.Add(entry.Key);continue;}
            try { SkinnedMeshRenderer r=s.renderer;
                if(r==null||r.sharedMesh==null||!Supported(r)||r.sharedMesh.GetInstanceID()!=s.meshId){
                    r=null;foreach(SkinnedMeshRenderer candidate in s.owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))if(candidate!=null&&candidate.sharedMesh!=null&&Supported(candidate)&&EvaanCompatibility.ResolveAnimatorShape(candidate,"face.M_Default")>=0){r=candidate;break;}
                    s.renderer=r;s.meshId=r==null?0:r.sharedMesh.GetInstanceID();if(r!=null)Note(entry.Key+":"+s.meshId,"Timeline face rebound: "+s.meshId);
                }
                if(nativeMode && r==null)Note("skiprenderer:"+entry.Key,"Native skipped: no supported renderer owner="+entry.Key);
                if(Mode==1 && r!=null)foreach(string c in new string[]{"mouth","eyes","brow"})if(EvaanCompatibility.KKPEOwnsChannel(r,c))Note("skipkkpe:"+r.GetInstanceID()+":"+c,"Native skipped "+c+": KKPE owns channel renderer="+r.GetInstanceID());
                if(nativeMode && r!=null){if(Time.frameCount-s.frame>2)Note("stale:"+entry.Key,"Native skipped: stale sample owner="+entry.Key);if(StudioFaceAnimator.ManualOwns(r))Note("manual:"+entry.Key,"Native skipped: manual animator owns renderer");}
                if(r==null||(nativeMode && Time.frameCount-s.frame>2)||(!nativeMode&&EvaanCompatibility.KKPEOwns(r))||StudioFaceAnimator.ManualOwns(r))continue;
                if(!nativeMode || (Time.frameCount-s.mouthFrame<=2 && (Mode==2 || !EvaanCompatibility.KKPEOwnsChannel(r,"mouth")))) Channel(r,"mouth",s.mp,s.mouth,"face.M_Default","face.M_Default_op");
                if(!nativeMode || (Time.frameCount-s.eyesFrame<=2 && (Mode==2 || !EvaanCompatibility.KKPEOwnsChannel(r,"eyes")))) Channel(r,"eyes",s.ep,s.eyes,"face.E_close","face.E_Default");
                if(!nativeMode || (Time.frameCount-s.browFrame<=2 && (Mode==2 || !EvaanCompatibility.KKPEOwnsChannel(r,"brow")))) Channel(r,"brow",s.bp,s.browOpen,null,null);
            }catch(Exception e){Note("apply:"+entry.Key,"Timeline apply failed: "+e);}
        }foreach(object k in dead)samples.Remove(k);
        ApplyGiddora();
    }
    void OnDestroy(){if(harmony!=null)harmony.UnpatchSelf();samples.Clear();reported.Clear();depth=0;}
}
