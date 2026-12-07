using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;
[BepInPlugin("local.headmod.skinningdiagnostics","Headmod Skinning Diagnostics","0.8.3.1")]
[BepInDependency("local.evaan.kkpe.compat")]
public sealed class SkinningDiagnostics : BaseUnityPlugin {
    void Awake(){Logger.LogInfo("Ctrl+F11: export read-only face skinning report");}
    void Update(){if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&Input.GetKeyDown(KeyCode.F11))try{Export();}catch(Exception e){Logger.LogError(e);}}
    static string F(float v){return v.ToString("R",CultureInfo.InvariantCulture);}
    static string PathOf(Transform t){string p="";while(t!=null){p="/"+t.name+p;t=t.parent;}return p;}
    static void Add(int i,float w,int[] counts,float[] sums,float[] maxima,Dictionary<int, bool> seen){if(w<=0||i<0||i>=counts.Length)return;if(!seen.ContainsKey(i)){seen.Add(i,true);counts[i]++;}sums[i]+=w;maxima[i]=Mathf.Max(maxima[i],w);}
    void Export(){
        string file=Path.Combine(Paths.BepInExRootPath,"HeadmodSkinning_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+".txt");
        Type cha=HarmonyLib.AccessTools.TypeByName("ChaControl");if(cha==null)throw new Exception("ChaControl not found");
        using(StreamWriter w=new StreamWriter(file)){
            foreach(UnityEngine.Object obj in UnityEngine.Object.FindObjectsOfType(cha)){
                Component owner=obj as Component;if(owner==null)continue;
                w.WriteLine("OWNER "+owner.GetInstanceID()+" "+PathOf(owner.transform));
                foreach(Transform t in owner.GetComponentsInChildren<Transform>(true))if(t.name.IndexOf("mouth",StringComparison.OrdinalIgnoreCase)>=0||t.name.IndexOf("lip",StringComparison.OrdinalIgnoreCase)>=0||t.name.IndexOf("hitomi",StringComparison.OrdinalIgnoreCase)>=0)w.WriteLine("SKELETON "+t.GetInstanceID()+" "+PathOf(t)+" scale="+t.localScale.ToString("F5")+" pos="+t.localPosition.ToString("F5"));
                foreach(SkinnedMeshRenderer r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
                    if(r==null||r.sharedMesh==null)continue;
                    Mesh m=r.sharedMesh;bool face=r.name.IndexOf("face",StringComparison.OrdinalIgnoreCase)>=0||m.GetBlendShapeIndex("face.M_Default")>=0;
                    if(!face)continue;
                    try{
                        w.WriteLine("RENDERER "+r.GetInstanceID()+" "+PathOf(r.transform)+" mesh="+m.name+" vertices="+m.vertexCount+" accepted="+EvaanCompatibility.IsEvaanSkin(r)+" family="+EvaanCompatibility.DetectedFamily(r)+" cardAuthorRae="+EvaanCompatibility.IsRaeRenderer(r));
                        Transform[] bones=r.bones; BoneWeight[] weights=m.boneWeights;
                        w.WriteLine("BONES="+bones.Length+" BINDPOSES="+m.bindposes.Length+" WEIGHT_RECORDS="+weights.Length);
                        int[] counts=new int[bones.Length];float[] sums=new float[bones.Length],maxima=new float[bones.Length];Dictionary<int, bool> seen=new Dictionary<int, bool>();
                        foreach(BoneWeight b in weights){seen.Clear();Add(b.boneIndex0,b.weight0,counts,sums,maxima,seen);Add(b.boneIndex1,b.weight1,counts,sums,maxima,seen);Add(b.boneIndex2,b.weight2,counts,sums,maxima,seen);Add(b.boneIndex3,b.weight3,counts,sums,maxima,seen);}
                        for(int i=0;i<bones.Length;i++)w.WriteLine("BONE "+i+" id="+(bones[i]==null?0:bones[i].GetInstanceID())+" path="+PathOf(bones[i])+" weightedVertices="+counts[i]+" sum="+F(sums[i])+" max="+F(maxima[i]));
                        for(int i=0;i<m.blendShapeCount;i++)w.WriteLine("SHAPE "+i+" "+m.GetBlendShapeName(i)+" weight="+F(r.GetBlendShapeWeight(i)));
                    }catch(Exception e){w.WriteLine("RENDERER ERROR "+e);}
                }
            }
        }
        Logger.LogInfo("Skinning report saved: "+file);
    }
}
