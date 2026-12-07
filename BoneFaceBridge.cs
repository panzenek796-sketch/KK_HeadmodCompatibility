using System;
using System.Collections;
using BepInEx;
using UnityEngine;

[BepInPlugin("local.evaan.bonebridge", "Evaan Bone Face Bridge", "0.8.3")]
[BepInDependency("local.evaan.kkpe.compat")]
public sealed class BoneFaceBridge : BaseUnityPlugin {
    sealed class State {
        public SkinnedMeshRenderer skin; public Transform bone; public int mesh, index=-1;
        public Vector3 scale, pos; public bool sampled, active, written;
        public float last, baseline; public int lastLog, lastWriteLog, lastBlockLog, lastEndLog;
    }
    readonly Hashtable states=new Hashtable();
    bool apply, bypass, probe, endFrame; float probeWeight; string target; float gain, max; float nextScan;
    Type cha;
    void Awake(){
        apply=Config.Bind<bool>("BoneBridge","ApplyExperimental",false,"Enable approximate mouth-width conversion after inspecting diagnostics.").Value;
        target=Config.Bind<string>("BoneBridge","WidthShape","face.M_is","Experimental target, not a verified equivalent.").Value;
        gain=Config.Bind<float>("BoneBridge","WidthGain",100f,"Weight per unit of local scale X above 1.").Value;
        max=Config.Bind<float>("BoneBridge","MaxWeight",30f,"Maximum added blendshape weight.").Value;
        bypass=Config.Bind<bool>("BoneBridge","IgnoreKKPEForTest",false,"Diagnostic only: bypass coarse KKPE ownership guard.").Value;
        endFrame=Config.Bind<bool>("BoneBridge","EndOfFrameWrite",false,"Experimental: reapply the requested weight at end of frame.").Value;
        StartCoroutine(EndFrameLoop());
        cha=HarmonyLib.AccessTools.TypeByName("ChaControl");
        Logger.LogInfo("Bone bridge 0.8.3 apply="+apply+" target="+target+" bypass="+bypass+" endFrame="+endFrame);
    }
    IEnumerator EndFrameLoop(){
        while(true){
            yield return new WaitForEndOfFrame();
            foreach(State s in states.Values){
                if(!s.written || s.skin==null || s.skin.sharedMesh==null || s.skin.sharedMesh.GetInstanceID()!=s.mesh || s.index<0)continue;
                float before=s.skin.GetBlendShapeWeight(s.index);
                if(endFrame && Mathf.Abs(before-s.last)>=0.01f){s.baseline=before;s.skin.SetBlendShapeWeight(s.index,s.last);}
                if(Time.frameCount-s.lastEndLog>=60){Logger.LogInfo("Bone bridge endframe: expected="+s.last+" before="+before+" after="+s.skin.GetBlendShapeWeight(s.index)+" reapply="+endFrame);s.lastEndLog=Time.frameCount;}
            }
        }
    }
    void Restore(State s){
        if(s.written && s.skin!=null && s.skin.sharedMesh!=null && s.skin.sharedMesh.GetInstanceID()==s.mesh && s.index>=0 && Mathf.Abs(s.skin.GetBlendShapeWeight(s.index)-s.last)<0.01f) s.skin.SetBlendShapeWeight(s.index,s.baseline);
        s.written=false;
    }
    void Update(){
        foreach(State s in states.Values){
            if(s.written && s.skin!=null && s.skin.sharedMesh!=null && s.skin.sharedMesh.GetInstanceID()==s.mesh && Time.frameCount-s.lastWriteLog>=60){
                Logger.LogInfo("Bone bridge readback: expected="+s.last+" observed="+s.skin.GetBlendShapeWeight(s.index));s.lastWriteLog=Time.frameCount;
            }
            Restore(s);
        }
        if(Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.F9)){probe=!probe;probeWeight=0;Logger.LogInfo("Bone bridge probe="+probe);}
        if(probe && Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.F10)){probeWeight=(probeWeight+25)%125;Logger.LogInfo("Bone bridge probe weight="+probeWeight);}
    }
    void Scan(){
        if(cha==null)return;
        Hashtable found=new Hashtable();
        foreach(UnityEngine.Object obj in UnityEngine.Object.FindObjectsOfType(cha)){
            Component owner=obj as Component; if(owner==null)continue;
            foreach(SkinnedMeshRenderer r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
                if(r==null||r.sharedMesh==null||r.sharedMesh.GetBlendShapeIndex("face.M_Default")<0||!(EvaanCompatibility.IsEvaanSkin(r) && !EvaanCompatibility.DetectedFamily(r).StartsWith("NASCA") && !EvaanCompatibility.DetectedFamily(r).StartsWith("KG ")))continue;
                int id=r.GetInstanceID(); State s=states[id] as State;
                if(s==null||s.mesh!=r.sharedMesh.GetInstanceID()){
                    if(s!=null)Restore(s);
                    s=new State();s.skin=r;s.mesh=r.sharedMesh.GetInstanceID();s.index=r.sharedMesh.GetBlendShapeIndex(target);
                    Transform match=null; int count=0;
                    foreach(Transform t in owner.GetComponentsInChildren<Transform>(true))if(t.name=="cf_J_MouthMove"){match=t;count++;}
                    if(count==1)s.bone=match;
                    bool weighted=false; if(s.bone!=null)foreach(Transform b in r.bones)if(b==s.bone){weighted=true;break;}
                    // Do not assume that a bone in the renderer array has nonzero vertex weights.
                    Logger.LogInfo("Bone bridge bind: owner="+owner.GetInstanceID()+" mesh="+s.mesh+" mouthBoneMatches="+count+" boneInSkinArray="+weighted+" targetIndex="+s.index);
                    // Avoid double deformation if the bone is referenced by this skin.
                    if(weighted)s.index=-1;
                    states[id]=s;
                }
                found[id]=true;break;
            }
        }
        ArrayList dead=new ArrayList();foreach(DictionaryEntry e in states)if(!found.ContainsKey(e.Key)){Restore((State)e.Value);dead.Add(e.Key);}foreach(object k in dead)states.Remove(k);
    }
    void LateUpdate(){
        if(Time.realtimeSinceStartup>=nextScan){nextScan=Time.realtimeSinceStartup+2f;Scan();}
        foreach(State s in states.Values){
            if(s.skin==null||s.bone==null||s.skin.sharedMesh==null||s.skin.sharedMesh.GetInstanceID()!=s.mesh)continue;
            Vector3 scale=s.bone.localScale,pos=s.bone.localPosition;
            bool changed=s.sampled&&((scale-s.scale).sqrMagnitude>0.00000001f||(pos-s.pos).sqrMagnitude>0.00000001f);
            if(changed){s.active=true;if(Time.frameCount-s.lastLog>30||s.lastLog==0){Logger.LogInfo("Bone bridge motion: mesh="+s.mesh+" scale="+scale.ToString("F4")+" pos="+pos.ToString("F4"));s.lastLog=Time.frameCount;}}
            s.scale=scale;s.pos=pos;s.sampled=true;
            if(s.index<0)continue;
            bool manual=StudioFaceAnimator.ManualOwns(s.skin), kkpe=EvaanCompatibility.KKPEOwns(s.skin);
            if(!probe && (!apply||!s.active||manual||(kkpe&&!bypass))){
                if(s.active && Time.frameCount-s.lastBlockLog>=60){Logger.LogInfo("Bone bridge blocked: apply="+apply+" manual="+manual+" kkpe="+kkpe+" bypass="+bypass);s.lastBlockLog=Time.frameCount;}continue;
            }
            float delta=Mathf.Clamp((scale.x-1f)*gain,0f,Mathf.Clamp(max,0f,100f));
            if(delta<=0f&&!probe)continue;
            s.baseline=s.skin.GetBlendShapeWeight(s.index);
            s.last=Mathf.Max(s.baseline,EvaanCompatibility.AnimatorWeight(s.skin,s.index,Mathf.Min(100f,s.baseline+delta)));
            if(probe)s.last=probeWeight;
            if(Time.frameCount-s.lastBlockLog>=60){Logger.LogInfo("Bone bridge request: mesh="+s.mesh+" target="+target+" before="+s.baseline+" delta="+delta+" requested="+s.last+" kkpe="+kkpe+" probe="+probe);s.lastBlockLog=Time.frameCount;}
            if(Mathf.Abs(s.last-s.baseline)<0.01f)continue;
            s.skin.SetBlendShapeWeight(s.index,s.last);s.written=true;
            if(Time.frameCount-s.lastWriteLog>=60){Logger.LogInfo("Bone bridge immediate: requested="+s.last+" observed="+s.skin.GetBlendShapeWeight(s.index)); /* next Update logs readback */ }
        }
    }
    void OnDisable(){foreach(State s in states.Values)Restore(s);states.Clear();}
}
