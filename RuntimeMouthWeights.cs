using System;
using System.IO;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;
[BepInPlugin("local.headmod.mouthweights","Experimental Mouth Weight Transfer","0.9.12")]
[BepInDependency("local.evaan.kkpe.compat")]
public sealed class RuntimeMouthWeights : BaseUnityPlugin {
    sealed class Backup { public SkinnedMeshRenderer r; public Mesh original, copy; public Transform[] bones, sources, proxies; public string key; public float opening=1f,width=1f,depth=1f, upper=0f, lower=0f, offset=0f, limit=3f, threshold=1f, compression=0f; }
    readonly List<Backup> backups = new List<Backup>();
    static readonly string[] names = {"cf_J_MouthMove","cf_J_Mouth_L","cf_J_Mouth_R","cf_J_MouthLow","cf_J_Mouthup"};
    string RefPath { get { return Path.Combine(Paths.ConfigPath,"HeadmodCompatibility.ReferenceMesh.bin"); } }
    void Awake(){Logger.LogInfo("Mouth weights 0.9.12: Ctrl+Shift+F6 save reference; F7 transfer; F8 restore (with Ctrl+Shift).");}
    string status=""; float until;
    void Notify(string message){status=message;until=Time.realtimeSinceStartup+8f;Logger.LogInfo(message);}
    bool panel; Vector2 scroll; Rect panelRect=new Rect(20,90,350,500);
    void OnGUI(){if(Time.realtimeSinceStartup<until)GUI.Box(new Rect(15,15,Mathf.Min(700,Screen.width-30),65),status);if(!panel)return;
        panelRect.width=Mathf.Min(350,Screen.width);panelRect.height=Mathf.Min(500,Screen.height);panelRect.x=Mathf.Clamp(panelRect.x,0,Mathf.Max(0,Screen.width-panelRect.width));panelRect.y=Mathf.Clamp(panelRect.y,0,Mathf.Max(0,Screen.height-panelRect.height));panelRect=GUI.Window(GetInstanceID(),panelRect,DrawPanel,"Headmod Compatibility - Mouth Adjustment");}
    void DrawPanel(int id){scroll=GUILayout.BeginScrollView(scroll);
        foreach(Backup b in backups){if(b.r==null||b.r.sharedMesh!=b.copy)continue;GUILayout.Label("Character: "+Owner(b.r));
            b.opening=Slider("Opening (local Y + rotation)",b.opening);b.width=Slider("Width (local X)",b.width);b.depth=Slider("Depth (local Z)",b.depth);
            b.offset=Slider("Opening offset (local Y)",b.offset);b.upper=Slider("Upper lip offset (local Y)",b.upper);b.lower=Slider("Lower lip offset (local Y)",b.lower);
            GUILayout.Label("Opening scale deviation limit (300% = off)");b.limit=Mathf.Round(GUILayout.HorizontalSlider(b.limit,0f,3f)*100f)/100f;GUILayout.Label(Mathf.RoundToInt(b.limit*100f)+"%");
            b.threshold=PositiveSlider("Opening threshold",b.threshold,3f);b.compression=PositiveSlider("Opening compression",b.compression,1f);
            if(GUILayout.Button("Save mouth profile"))CharacterProfiles.Save(b.key,"mouth",new float[]{b.opening,b.width,b.depth,b.offset,b.upper,b.lower,b.limit,b.threshold,b.compression});
            if(GUILayout.Button("Load mouth profile"))LoadMouth(b);
            if(GUILayout.Button("Delete mouth profile")){CharacterProfiles.Delete(b.key,"mouth");LoadMouth(b);}
            GUILayout.Label(CharacterProfiles.Status);
            if(GUILayout.Button("Reset defaults")){b.opening=b.width=b.depth=1f;b.upper=b.lower=b.offset=0f;b.limit=3f;b.threshold=1f;b.compression=0f;}}
        if(backups.Count==0)GUILayout.Label("Apply transfer first (Ctrl+Shift+F7)");GUILayout.EndScrollView();if(GUILayout.Button("Close"))panel=false;GUI.DragWindow(new Rect(0,0,panelRect.width,22));}
    static void LoadMouth(Backup b){b.opening=b.width=b.depth=1f;b.offset=b.upper=b.lower=b.compression=0f;b.limit=3f;b.threshold=1f;float[] v=CharacterProfiles.Read(b.key,"mouth",9);if(v==null)return;b.opening=Mathf.Clamp(v[0],-3f,3f);b.width=Mathf.Clamp(v[1],-3f,3f);b.depth=Mathf.Clamp(v[2],-3f,3f);b.offset=Mathf.Clamp(v[3],-3f,3f);b.upper=Mathf.Clamp(v[4],-3f,3f);b.lower=Mathf.Clamp(v[5],-3f,3f);b.limit=Mathf.Clamp(v[6],0f,3f);b.threshold=Mathf.Clamp(v[7],0f,3f);b.compression=Mathf.Clamp01(v[8]);}
    static float PositiveSlider(string label,float value,float max){GUILayout.Label(label);float v=Mathf.Round(GUILayout.HorizontalSlider(value,0f,max)*100f)/100f;GUILayout.Label(Mathf.RoundToInt(v*100f)+"%");return v;}
    static float Compress(float value,float threshold,float amount){float a=Mathf.Abs(value);if(amount<=0f||a<=threshold)return value;float excess=a-threshold;float reduced=excess/(1f+amount*excess*4f);return Mathf.Sign(value)*(threshold+reduced);}
    static float Slider(string label,float value){GUILayout.Label(label); GUILayout.BeginHorizontal(); float next=GUILayout.HorizontalSlider(value,-3f,3f); int percent=Mathf.RoundToInt(next*100f); if(GUILayout.Button("-",GUILayout.Width(25)))percent--; string entered=GUILayout.TextField(percent.ToString(),GUILayout.Width(55)); int parsed; if(int.TryParse(entered,out parsed))percent=parsed; if(GUILayout.Button("+",GUILayout.Width(25)))percent++; GUILayout.Label("%"); GUILayout.EndHorizontal(); return Mathf.Clamp(percent,-300,300)/100f;}
    void LateUpdate(){foreach(Backup b in backups){if(b.r==null||b.r.sharedMesh!=b.copy||b.sources==null)continue;try{Adjust(b);}catch(Exception e){Logger.LogWarning(e);ReleaseProxies(b);}}}
    void ReleaseProxies(Backup b){if(b.proxies==null)return;if(b.r!=null&&b.r.sharedMesh==b.copy){Transform[] original=b.r.bones;for(int k=0;k<b.sources.Length;k++)original[b.bones.Length+k]=b.sources[k];b.r.bones=original;}foreach(Transform t in b.proxies)if(t!=null)Destroy(t.gameObject);b.proxies=null;}
    void Adjust(Backup b){if(b.opening==1f&&b.width==1f&&b.depth==1f&&b.upper==0f&&b.lower==0f&&b.offset==0f&&b.limit==3f&&b.compression==0f){ReleaseProxies(b);return;}Transform src=b.sources[0];if(src==null)return;
        if(b.proxies==null){b.proxies=new Transform[b.sources.Length];for(int k=0;k<b.sources.Length;k++){Transform t=new GameObject("HMC_Adjust_"+k).transform;b.proxies[k]=t;Transform parent=b.sources[k].parent;for(int j=0;j<k;j++)if(parent==b.sources[j]){parent=b.proxies[j];break;}t.SetParent(parent,false);}
        Transform[] bones=b.r.bones;for(int k=0;k<b.proxies.Length;k++)bones[b.bones.Length+k]=b.proxies[k];b.r.bones=bones;}
        for(int k=0;k<b.sources.Length;k++){Transform a=b.sources[k],t=b.proxies[k];if(a==null||t==null)continue;t.localPosition=a.localPosition;t.localRotation=a.localRotation;t.localScale=a.localScale;}
        Transform p=b.proxies[0];Vector3 pos=src.localPosition,sc=src.localScale;p.localPosition=new Vector3(pos.x*b.width,pos.y*b.opening,pos.z*b.depth);p.localScale=new Vector3(1f+(sc.x-1f)*b.width,1f+(sc.y-1f)*b.opening,1f+(sc.z-1f)*b.depth);float angle;Vector3 axis;Quaternion q=src.localRotation;if(q.w<0f)q=new Quaternion(-q.x,-q.y,-q.z,-q.w);q.ToAngleAxis(out angle,out axis);p.localRotation=angle<0.001f?Quaternion.identity:Quaternion.AngleAxis(angle*b.opening,axis);
        // Compression operates on normalized proxy motion, not measured lip distance.
        if(b.compression>0f){Vector3 cp=p.localPosition;cp.y=Compress(cp.y/0.01f,b.threshold,b.compression)*0.01f;p.localPosition=cp;Vector3 cs=p.localScale;cs.y=1f+Compress(cs.y-1f,b.threshold,b.compression);p.localScale=cs;float ca=angle*b.opening;p.localRotation=angle<0.001f?Quaternion.identity:Quaternion.AngleAxis(Compress(ca/30f,b.threshold,b.compression)*30f,axis);}
        // Offsets are local units: 100% = 0.01 Unity units.
        Vector3 pp=p.localPosition;pp.y+=b.offset*0.01f;p.localPosition=pp;
        if(b.limit<3f){Vector3 ps=p.localScale;ps.y=1f+Mathf.Clamp(ps.y-1f,-b.limit,b.limit);p.localScale=ps;}
        Vector3 up=b.proxies[4].localPosition;up.y+=b.upper*0.01f;b.proxies[4].localPosition=up;
        Vector3 low=b.proxies[3].localPosition;low.y+=b.lower*0.01f;b.proxies[3].localPosition=low;
    }
    readonly Dictionary<Transform,Reference> sceneReferences=new Dictionary<Transform,Reference>();
    float nextScan;
    readonly Dictionary<int,string> rejected=new Dictionary<int,string>();
    Reference Reject(SkinnedMeshRenderer r,string reason){int id=r.GetInstanceID();string old;if(!rejected.TryGetValue(id,out old)||old!=reason){if(rejected.Count>2048)rejected.Clear();rejected[id]=reason;Logger.LogInfo("Scene donor rejected: renderer="+id+" reason="+reason);}return null;}
    void ScanDonors(){
        if(Time.realtimeSinceStartup<nextScan)return;nextScan=Time.realtimeSinceStartup+0.5f;
        List<Transform> dead=new List<Transform>();foreach(Transform t in sceneReferences.Keys)if(t==null)dead.Add(t);foreach(Transform t in dead)sceneReferences.Remove(t);
        foreach(SkinnedMeshRenderer r in UnityEngine.Object.FindObjectsOfType(typeof(SkinnedMeshRenderer))){if(r==null||r.sharedMesh==null||r.name!="cf_O_face")continue;Transform owner=Owner(r);if(owner==null){Reject(r,"no female owner in hierarchy: "+r.transform.root.name);continue;}if(sceneReferences.ContainsKey(owner))continue;try{Reference d=Capture(r);if(d!=null){sceneReferences.Add(owner,d);Notify("Scene donor cached: owner="+owner.GetInstanceID()+" vertices="+d.points.Length);}}catch(Exception e){Logger.LogWarning(e);}}
    }
    void Update(){ScanDonors();if(!(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))||!(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)))return;try{if(Input.GetKeyDown(KeyCode.F9))panel=!panel;if(Input.GetKeyDown(KeyCode.F6)){nextScan=0;ScanDonors();SaveReference();}if(Input.GetKeyDown(KeyCode.F8)){Restore();Notify("Original meshes restored");}if(Input.GetKeyDown(KeyCode.F7))Apply();}catch(Exception e){Logger.LogError(e);Notify("Operation failed: "+e.Message);}}
    void OnDestroy(){Restore();}
    void Restore(){foreach(Backup b in backups){ReleaseProxies(b);if(b.r!=null&&b.r.sharedMesh==b.copy){float[] w=new float[b.copy.blendShapeCount];for(int i=0;i<w.Length;i++)w[i]=b.r.GetBlendShapeWeight(i);b.r.bones=b.bones;b.r.sharedMesh=b.original;for(int i=0;i<w.Length&&i<b.original.blendShapeCount;i++)b.r.SetBlendShapeWeight(i,w[i]);}if(b.copy!=null)Destroy(b.copy);}backups.Clear();Logger.LogInfo("Mouth weights restored");}
    static int Index(Transform[] bones,string name){for(int i=0;i<bones.Length;i++)if(bones[i]!=null&&bones[i].name==name)return i;return -1;}
    static float Weight(BoneWeight b,int i){return (b.boneIndex0==i?b.weight0:0)+(b.boneIndex1==i?b.weight1:0)+(b.boneIndex2==i?b.weight2:0)+(b.boneIndex3==i?b.weight3:0);}
    static Transform Find(Transform root,string name){Transform found=null;foreach(Transform t in root.GetComponentsInChildren<Transform>(true))if(t.name==name){if(found!=null)return null;found=t;}return found;}
    static Transform Owner(SkinnedMeshRenderer r){Transform t=r.transform;while(t!=null){if(t.name.StartsWith("chaF_",StringComparison.OrdinalIgnoreCase)||t.name.StartsWith("chaF(",StringComparison.OrdinalIgnoreCase)||string.Equals(t.name,"chaF",StringComparison.OrdinalIgnoreCase))return t;t=t.parent;}return null;}
    static Vector3[] Points(Mesh m,int baseIndex,Transform baseBone,Transform mouth){Vector3[] v=m.vertices;Matrix4x4 bind=m.bindposes[baseIndex];Vector3 pivot=baseBone.InverseTransformPoint(mouth.position);for(int i=0;i<v.Length;i++)v[i]=bind.MultiplyPoint3x4(v[i])-pivot;return v;}
    static bool Neutral(Transform t){return t!=null&&(t.localScale-Vector3.one).sqrMagnitude<0.0001f&&t.localPosition.sqrMagnitude<0.000001f&&Quaternion.Angle(t.localRotation,Quaternion.identity)<1f;}
    sealed class Reference { public Vector3[] points; public float[,] weights; }
    Reference Capture(SkinnedMeshRenderer r){
        Mesh m=r.sharedMesh;Transform[] bones=r.bones;Transform owner=Owner(r);if(owner==null)return Reject(r,"not female");foreach(Backup b in backups)if(b.copy==m)return Reject(r,"runtime modified mesh");
        Transform face=Find(owner,"cf_J_FaceBase");int anchor=Index(bones,"cf_J_FaceRoot");int[] ids=new int[names.Length];for(int k=0;k<ids.Length;k++){ids[k]=Index(bones,names[k]);if(ids[k]<0)return Reject(r,"missing "+names[k]);}
        if(face==null||anchor<0||m.bindposes.Length!=bones.Length)return Reject(r,"FaceBase missing/ambiguous, FaceRoot missing or bindpose mismatch");
        Vector3[] v=m.vertices;BoneWeight[] w=m.boneWeights;if(v.Length!=w.Length||v.Length==0||v.Length>100000)return Reject(r,"invalid mesh weights");
        Matrix4x4 bind=face.worldToLocalMatrix*bones[anchor].localToWorldMatrix*m.bindposes[anchor];Vector3 pivot=bind.MultiplyPoint3x4(m.bindposes[ids[0]].inverse.MultiplyPoint3x4(Vector3.zero));Reference data=new Reference();data.points=v;data.weights=new float[v.Length,names.Length];int count=0;
        int corrected=0, skipped=0; string firstBad=null;
        for(int i=0;i<v.Length;i++){
            v[i]=bind.MultiplyPoint3x4(v[i])-pivot;
            if(!Finite(v[i].x)||!Finite(v[i].y)||!Finite(v[i].z))return Reject(r,"invalid vertex position");
            float total=0; bool bad=false, fix=false;
            for(int k=0;k<ids.Length;k++){
                float x=Weight(w[i],ids[k]);
                if(!Finite(x)||x< -0.001f||x>1.001f){bad=true;if(firstBad==null)firstBad="vertex="+i+" bone="+names[k]+" weight="+x.ToString("R");break;}
                float y=Mathf.Clamp01(x);if(y!=x)fix=true;data.weights[i,k]=y;total+=y;
            }
            if(total>1.005f){bad=true;if(firstBad==null)firstBad="vertex="+i+" sum="+total.ToString("R");}
            if(bad){skipped++;for(int k=0;k<ids.Length;k++)data.weights[i,k]=0;continue;}
            if(total>1f){for(int k=0;k<ids.Length;k++)data.weights[i,k]/=total;total=1f;fix=true;}
            if(fix)corrected++;if(total>0.05f)count++;
        }
        if(skipped>Mathf.Max(1,v.Length/100)||skipped>Mathf.Max(1,count/20))return Reject(r,"excess invalid weights: skipped="+skipped+" valid mouth="+count+" first="+firstBad);
        if(count<20)return Reject(r,"insufficient weighted mouth vertices: "+count+" skipped="+skipped+" first="+firstBad);
        Logger.LogInfo("Reference candidate vertices="+v.Length+" mouth weighted="+count+" normalized="+corrected+" skipped="+skipped+" first invalid="+firstBad);return data;
    }
    void SaveReference(){Reference data=null;foreach(SkinnedMeshRenderer r in UnityEngine.Object.FindObjectsOfType(typeof(SkinnedMeshRenderer))){if(r==null||r.sharedMesh==null||r.name!="cf_O_face")continue;try{data=Capture(r);if(data!=null)break;}catch(Exception e){Logger.LogWarning(e);}}if(data==null){Notify("No eligible weighted female head found");return;}
        string tmp=RefPath+".tmp";using(BinaryWriter w=new BinaryWriter(File.Create(tmp))){w.Write(8601);w.Write(data.points.Length);for(int i=0;i<data.points.Length;i++){Vector3 v=data.points[i];w.Write(v.x);w.Write(v.y);w.Write(v.z);for(int k=0;k<names.Length;k++)w.Write(data.weights[i,k]);}}if(File.Exists(RefPath))File.Replace(tmp,RefPath,null);else File.Move(tmp,RefPath);Notify("Reference saved: "+data.points.Length+" vertices");}
    static bool Finite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
    Reference LoadReference(){using(BinaryReader r=new BinaryReader(File.OpenRead(RefPath))){if(r.ReadInt32()!=8601)throw new System.IO.IOException("Invalid reference format");int n=r.ReadInt32();if(n<10||n>100000||r.BaseStream.Length!=8L+n*32L)throw new System.IO.IOException("Invalid reference length");Reference d=new Reference();d.points=new Vector3[n];d.weights=new float[n,names.Length];for(int i=0;i<n;i++){float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();if(!Finite(x)||!Finite(y)||!Finite(z))throw new System.IO.IOException("Invalid point");d.points[i]=new Vector3(x,y,z);float sum=0;for(int k=0;k<names.Length;k++){float w=r.ReadSingle();if(!Finite(w)||w<0||w>1)throw new System.IO.IOException("Invalid weight");d.weights[i,k]=w;sum+=w;}if(sum>1.001f)throw new System.IO.IOException("Invalid weight sum");}return d;}}
    void Apply(){Restore();int targets=0,sceneUsed=0,fileUsed=0;Reference fallback=null;foreach(SkinnedMeshRenderer r in UnityEngine.Object.FindObjectsOfType(typeof(SkinnedMeshRenderer))){if(r==null||r.sharedMesh==null||r.name!="cf_O_face"||!(EvaanCompatibility.IsEvaanSkin(r) && !EvaanCompatibility.DetectedFamily(r).StartsWith("NASCA") && !EvaanCompatibility.DetectedFamily(r).StartsWith("KG "))||Index(r.bones,names[0])>=0)continue;targets++;try{Reference d;Transform owner=Owner(r);if(owner!=null&&sceneReferences.TryGetValue(owner,out d)){sceneUsed++;Logger.LogInfo("Using scene donor: owner="+owner.GetInstanceID());}else{if(fallback==null&&File.Exists(RefPath))fallback=LoadReference();d=fallback;if(d!=null)fileUsed++;Logger.LogInfo("No matching scene donor; using saved reference if available");}if(d==null){Logger.LogWarning("Transfer skipped: no reference");continue;}Transfer(d,r);}catch(Exception e){Logger.LogError(e);}}Notify("Transfer complete: "+backups.Count+" / "+targets+" targets modified | Scene donor: "+sceneUsed+" | Saved donor: "+fileUsed);}
    void Transfer(Reference d,SkinnedMeshRenderer r){Mesh m=r.sharedMesh;Transform[] rb=r.bones;int ri=Index(rb,"cf_J_FaceBase");Transform owner=Owner(r);if(ri<0||owner==null||m.bindposes.Length!=rb.Length){Logger.LogWarning("Transfer rejected: target FaceBase or bindposes");return;}Transform[] extra=new Transform[names.Length];for(int k=0;k<names.Length;k++){extra[k]=Find(owner,names[k]);if(extra[k]==null||Index(rb,names[k])>=0){Logger.LogWarning("Transfer rejected: "+names[k]);return;}}Transform mouth=extra[0];Vector3 savedPosition=mouth.localPosition,savedScale=mouth.localScale;Quaternion savedRotation=mouth.localRotation;
        try { if(!Neutral(mouth)){Logger.LogInfo("Temporarily neutralizing MouthMove: position="+savedPosition+" scale="+savedScale+" rotation="+savedRotation);mouth.localPosition=Vector3.zero;mouth.localRotation=Quaternion.identity;mouth.localScale=Vector3.one;}
        Vector3[] dp=d.points,rp=Points(m,ri,rb[ri],extra[0]);BoneWeight[] rw=m.boneWeights;if(rw.Length!=rp.Length)return;
        List<Transform> bones=new List<Transform>(rb);List<Matrix4x4> binds=new List<Matrix4x4>(m.bindposes);for(int k=0;k<extra.Length;k++){bones.Add(extra[k]);binds.Add(extra[k].worldToLocalMatrix*rb[ri].localToWorldMatrix*m.bindposes[ri]);}
        // Prefer localized expression deltas; broad expressions can move most of the face.
        float[] mask=new float[rp.Length]; Vector3[] delta=new Vector3[rp.Length], normals=new Vector3[rp.Length], tangents=new Vector3[rp.Length];
        int localized=0; float peak=0;
        bool hasEvaanShapes=false; for(int sh=0;sh<m.blendShapeCount;sh++) if(m.GetBlendShapeName(sh).StartsWith("face.M_",StringComparison.OrdinalIgnoreCase)){hasEvaanShapes=true;break;}
        string mouthPrefix=hasEvaanShapes?"face.M_":"kuti_face.f00_";
        Logger.LogInfo("Mouth mask family: "+mouthPrefix);
        for(int sh=0;sh<m.blendShapeCount;sh++){
            if(!m.GetBlendShapeName(sh).StartsWith(mouthPrefix,StringComparison.OrdinalIgnoreCase))continue;
            for(int f=0;f<m.GetBlendShapeFrameCount(sh);f++){
                m.GetBlendShapeFrameVertices(sh,f,delta,normals,tangents); int active=0; float top=0;
                for(int i=0;i<delta.Length;i++){float a=delta[i].magnitude;if(a>0.00001f)active++;top=Mathf.Max(top,a);}
                if(active<20||active>rp.Length/5||top<0.0001f)continue;
                localized++;for(int i=0;i<delta.Length;i++){mask[i]=Mathf.Max(mask[i],delta[i].magnitude);peak=Mathf.Max(peak,mask[i]);}
            }
        }
        Vector3 dlo=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue), dhi=-dlo, tlo=dlo, thi=dhi; int dc=0,tc=0;
        for(int j=0;j<dp.Length;j++){float sum=0;for(int k=0;k<names.Length;k++)sum+=d.weights[j,k];if(sum<=0.05f)continue;dlo=Vector3.Min(dlo,dp[j]);dhi=Vector3.Max(dhi,dp[j]);dc++;}
        for(int i=0;i<rp.Length;i++){if(peak<=0||mask[i]<peak*0.08f||Weight(rw[i],ri)<0.999f)continue;tlo=Vector3.Min(tlo,rp[i]);thi=Vector3.Max(thi,rp[i]);tc++;}
        bool hybrid=localized>0&&tc>=20&&tc<rp.Length/3&&dc>=20;
        Vector3 ds=dhi-dlo,ts=thi-tlo;
        if(hybrid&&(ts.x<0.001f||ts.y<0.001f||ts.z<0.001f))hybrid=false;
        Logger.LogInfo("Hybrid mask: localized frames="+localized+" candidates="+tc+" donor="+dc+" enabled="+hybrid);
        if(!hybrid){Logger.LogWarning("Transfer rejected: no reliable localized mouth mask");return;}
        int changed=0; int[] counts=new int[names.Length]; float[] sums=new float[names.Length];
        int[] nearest=new int[4]; float[] distances=new float[4]; float[] weights=new float[names.Length];
        for(int i=0;i<rp.Length;i++){
            if(Weight(rw[i],ri)<0.999f||mask[i]<peak*0.08f)continue;
            Vector3 qpoint=new Vector3(dlo.x+(rp[i].x-tlo.x)*ds.x/ts.x,dlo.y+(rp[i].y-tlo.y)*ds.y/ts.y,dlo.z+(rp[i].z-tlo.z)*ds.z/ts.z);
            for(int n=0;n<4;n++){nearest[n]=-1;distances[n]=0.015f*0.015f;}
            for(int j=0;j<dp.Length;j++){float dw=0;for(int k=0;k<names.Length;k++)dw+=d.weights[j,k];if(dw<=0.05f)continue;float q=(qpoint-dp[j]).sqrMagnitude;for(int n=0;n<4;n++){if(q>=distances[n])continue;for(int t=3;t>n;t--){nearest[t]=nearest[t-1];distances[t]=distances[t-1];}nearest[n]=j;distances[n]=q;break;}}
            if(nearest[0]<0)continue;
            Array.Clear(weights,0,weights.Length);float denom=0;
            for(int n=0;n<4;n++){if(nearest[n]<0)continue;float f=1f/Mathf.Max(distances[n],0.00000001f);denom+=f;for(int k=0;k<names.Length;k++)weights[k]+=f*d.weights[nearest[n],k];}
            float total=0;for(int k=0;k<names.Length;k++){weights[k]/=denom;total+=weights[k];}if(total<0.05f)continue;
            float cap=Mathf.Min(0.65f,total)*Mathf.Clamp01(mask[i]/(peak*0.25f));int[] ids=new int[4];float[] vals=new float[4];ids[0]=ri;vals[0]=1f-cap;float kept=0;
            for(int n=1;n<4;n++){int best=-1;float max=0;for(int k=0;k<names.Length;k++)if(weights[k]>max){max=weights[k];best=k;}if(best<0||max<0.0001f)break;ids[n]=rb.Length+best;vals[n]=cap*max/total;kept+=vals[n];weights[best]=0;counts[best]++;sums[best]+=vals[n];}
            vals[0]=1f-kept;for(int x=0;x<4;x++)for(int y=x+1;y<4;y++)if(vals[y]>vals[x]){float f=vals[x];vals[x]=vals[y];vals[y]=f;int z=ids[x];ids[x]=ids[y];ids[y]=z;}
            BoneWeight bw=new BoneWeight();bw.boneIndex0=ids[0];bw.boneIndex1=ids[1];bw.boneIndex2=ids[2];bw.boneIndex3=ids[3];bw.weight0=vals[0];bw.weight1=vals[1];bw.weight2=vals[2];bw.weight3=vals[3];rw[i]=bw;changed++;
        }
        for(int k=0;k<names.Length;k++)Logger.LogInfo("Proposed mouth weights: "+names[k]+" vertices="+counts[k]+" sum="+sums[k]);
        if(changed<10||changed>rp.Length/3){Logger.LogWarning("Mouth weights rejected: "+changed+" / "+rp.Length);return;}Mesh copy=UnityEngine.Object.Instantiate(m) as Mesh;if(copy==null){Logger.LogWarning("Transfer rejected: mesh clone failed");return;}Backup backup=new Backup();backup.r=r;backup.original=m;backup.copy=copy;backup.bones=rb;backup.sources=extra;float[] shape=new float[m.blendShapeCount];for(int i=0;i<shape.Length;i++)shape[i]=r.GetBlendShapeWeight(i);try{copy.bindposes=binds.ToArray();copy.boneWeights=rw;r.bones=bones.ToArray();r.sharedMesh=copy;for(int i=0;i<shape.Length;i++)r.SetBlendShapeWeight(i,shape[i]);backup.key=CharacterProfiles.Key(r);LoadMouth(backup);backups.Add(backup);Logger.LogInfo("Mouth weights applied: "+r.GetInstanceID()+" vertices="+changed+" / "+rp.Length);}catch{r.bones=rb;r.sharedMesh=m;Destroy(copy);throw;}
        } finally { if(mouth!=null){mouth.localPosition=savedPosition;mouth.localRotation=savedRotation;mouth.localScale=savedScale;Logger.LogInfo("MouthMove original transform restored");} }
    }
}
