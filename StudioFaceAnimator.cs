using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Globalization;
using BepInEx;
using UnityEngine;

[BepInPlugin("local.studio.faceanimator", "Studio Face Animator", "0.6.0")]
[BepInDependency("local.evaan.kkpe.compat")]
public sealed class StudioFaceAnimator : BaseUnityPlugin {
    private SkinnedMeshRenderer face;
    private Mesh mesh;
    private static StudioFaceAnimator instance;
    internal static bool ManualOwns(SkinnedMeshRenderer r) { return instance!=null && instance.playing && instance.face==r; }
    private readonly Dictionary<string,string[]> map = new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int,float> saved = new Dictionary<int,float>();
    private readonly List<Cue> cues = new List<Cue>();
    private bool playing, visible, synced;
    private delegate float TimelineTimeGetter();
    private delegate bool TimelinePlayingGetter();
    private delegate void SafeOperation();
    private TimelineTimeGetter timelineTime;
    private TimelinePlayingGetter timelinePlaying;
    private void BindTimeline() {
        Type type=Type.GetType("Timeline.Timeline,Timeline",false);
        if(type==null) throw new InvalidOperationException("Timeline not loaded");
        var time=type.GetProperty("playbackTime",BindingFlags.Public|BindingFlags.Static);
        var play=type.GetProperty("isPlaying",BindingFlags.Public|BindingFlags.Static);
        if(time==null || play==null || time.PropertyType!=typeof(float) || play.PropertyType!=typeof(bool)) throw new InvalidOperationException("Unsupported Timeline API");
        timelineTime=(TimelineTimeGetter)Delegate.CreateDelegate(typeof(TimelineTimeGetter),time.GetGetMethod());
        timelinePlaying=(TimelinePlayingGetter)Delegate.CreateDelegate(typeof(TimelinePlayingGetter),play.GetGetMethod());
    }
    private float start;
    private string status = "Automatic KKPE mapping active; manual cues optional", folder;
    private Rect window = new Rect(30,80,420,360);
    private sealed class Cue { public float time; public string key; public float weight; }
    private void Awake() {
        instance=this;
        folder = Path.Combine(Paths.BepInExRootPath,"StudioFaceAnimator");
        Directory.CreateDirectory(folder);
        Logger.LogInfo("Ctrl+F7: Studio Face Animator window");
    }
    private void Update() {
        if(Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) && Input.GetKeyDown(KeyCode.F7)) visible=!visible;
    }
    private void OnGUI() { if(visible) window=GUI.Window(784321,window,Draw,"Studio Face Animator"); }
    private void Draw(int id) {
        GUILayout.Label(status);
        if(GUILayout.Button("Select next face")) Safe(NextFace);
        if(GUILayout.Button("Export face inventory")) Safe(Inventory);
        if(GUILayout.Button("Reload mapping and play cues")) Safe(delegate { Play(false); });
        if(GUILayout.Button("Reload cues / follow Timeline")) Safe(delegate { Play(true); });
        if(GUILayout.Button("Stop and restore")) Safe(Restore);
        if(GUILayout.Button("Close window")) visible=false;
        GUI.DragWindow();
    }
    private void Safe(SafeOperation a) { try { a(); } catch(Exception e) { Restore(); status=e.Message; Logger.LogError(e); } }
    private bool Valid() { return face!=null && mesh!=null && face.sharedMesh==mesh; }
    private void NextFace() {
        Restore();
        var list=new List<SkinnedMeshRenderer>();
        foreach(var r in UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>())
            if(r!=null && r.sharedMesh!=null && r.sharedMesh.blendShapeCount>0 && r.name=="cf_O_face") list.Add(r);
        list.Sort((a,b)=>a.GetInstanceID().CompareTo(b.GetInstanceID()));
        if(list.Count==0) { face=null; mesh=null; status="No face renderer found"; return; }
        int n=(list.IndexOf(face)+1)%list.Count; face=list[n]; mesh=face.sharedMesh;
        status="Face "+(n+1)+"/"+list.Count+": "+mesh.name+" #"+face.GetInstanceID();
    }
    private void Inventory() {
        if(!Valid()) throw new InvalidOperationException("Select a face first");
        string path=Path.Combine(folder,"inventory.txt");
        using(var w=new StreamWriter(path,false)) {
            w.WriteLine(mesh.name+" vertices="+mesh.vertexCount+" bones="+face.bones.Length);
            for(int i=0;i<mesh.blendShapeCount;i++) w.WriteLine(i+"\t"+mesh.GetBlendShapeName(i)+"\t"+face.GetBlendShapeWeight(i).ToString(CultureInfo.InvariantCulture));
        }
        status="Inventory saved: "+path;
    }
    private float Number(string s) {
        float v=float.Parse(s,CultureInfo.InvariantCulture);
        if(float.IsNaN(v)||float.IsInfinity(v)) throw new FormatException("Non-finite number"); return v;
    }
    private IEnumerable<string> Lines(string name) {
        foreach(string raw in File.ReadAllLines(Path.Combine(folder,name))) { string s=raw.Trim(); if(s.Length>0 && !s.StartsWith("#")) yield return s; }
    }
    private int Resolve(string key) {
        string[] names; if(!map.TryGetValue(key,out names)) throw new FormatException("Unknown mapping: "+key);
        foreach(string name in names) { int i=EvaanCompatibility.ResolveAnimatorShape(face,name.Trim()); if(i>=0) return i; }
        throw new FormatException("No matching blendshape: "+key);
    }
    private void Play(bool follow) {
        Restore(); if(!Valid()) throw new InvalidOperationException("Select a face first");
        if(follow) BindTimeline();
        map.Clear(); cues.Clear();
        foreach(string s in Lines("mapping.txt")) { int p=s.IndexOf('='); if(p<1) throw new FormatException(s); map.Add(s.Substring(0,p).Trim(),s.Substring(p+1).Split('|')); }
        float last=-1;
        foreach(string s in Lines("cues.txt")) {
            string[] a=s.Split(';'); if(a.Length!=3) throw new FormatException(s);
            float t=Number(a[0]), v=Number(a[2]); if(t<0||t<last||v<0||v>100) throw new FormatException(s);
            string key=a[1].Trim(); int i=Resolve(key); if(!saved.ContainsKey(i)) saved.Add(i,face.GetBlendShapeWeight(i));
            cues.Add(new Cue{time=t,key=key,weight=v}); last=t;
        }
        if(cues.Count==0) throw new FormatException("Empty cues");
        start=Time.realtimeSinceStartup; synced=follow; playing=true; status=follow?"Following Timeline":"Playing timed facial cues";
    }
    private void LateUpdate() {
        if(!playing) return;
        if(!Valid()) {
            if(face==null || face.sharedMesh==null) { Restore(); status="Renderer replaced; select face again"; return; }
            mesh=face.sharedMesh; saved.Clear();
            try { foreach(Cue c in cues) { int i=Resolve(c.key); if(!saved.ContainsKey(i)) saved.Add(i,face.GetBlendShapeWeight(i)); } Logger.LogInfo("Face mesh rebound: "+mesh.name); }
            catch(Exception e) { Restore(); Logger.LogWarning(e); return; }
        }
        if(EvaanCompatibility.KKPEOwns(face)) { status="KKPE priority; manual cues suspended"; return; }
        try {
            float t=synced?timelineTime():Time.realtimeSinceStartup-start;
            if(float.IsNaN(t)||float.IsInfinity(t)) throw new InvalidOperationException("Invalid Timeline time");
            t=Mathf.Max(0f,t);
            if(synced) status="Timeline "+t.ToString("F2",CultureInfo.InvariantCulture)+" s / "+(timelinePlaying()?"Playing":"Paused / scrub");
            if(!synced && t>cues[cues.Count-1].time+0.5f) { Restore(); status="Finished; restored"; return; }
            foreach(var p in saved) {
                float prevT=0, prevV=p.Value, nextT=0, nextV=0; bool next=false;
                foreach(Cue c in cues) { if(Resolve(c.key)!=p.Key) continue; if(c.time<=t) {prevT=c.time;prevV=c.weight;} else {nextT=c.time;nextV=c.weight;next=true;break;} }
                face.SetBlendShapeWeight(p.Key,EvaanCompatibility.AnimatorWeight(face,p.Key,next && nextT>prevT?Mathf.Lerp(prevV,nextV,Mathf.Clamp01((t-prevT)/(nextT-prevT))):prevV));
            }
        } catch(Exception e) { Logger.LogError(e); Restore(); status=e.Message; }
    }
    private void Restore() {
        playing=false; synced=false; if(Valid() && !EvaanCompatibility.KKPEOwns(face)) foreach(var p in saved) face.SetBlendShapeWeight(p.Key,p.Value); saved.Clear(); status="Stopped";
    }
    private void OnDestroy() { Restore(); }
}
