using System;
using System.IO;
using System.Globalization;
using BepInEx;
using UnityEngine;
[BepInPlugin("local.headmod.geometrydiagnostics","Headmod Geometry Diagnostics","0.8.9")]
public sealed class GeometryDiagnostics : BaseUnityPlugin {
 static string F(float x){return x.ToString("R",CultureInfo.InvariantCulture);}
 static string V(Vector3 v){return F(v.x)+","+F(v.y)+","+F(v.z);}
 void Awake(){Logger.LogInfo("Ctrl+Shift+F10: export face geometry (read only)");}
 void Update(){if((Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))&&(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))&&Input.GetKeyDown(KeyCode.F10))try{Export();}catch(Exception e){Logger.LogError(e);}}
 void Export(){string dir=Path.Combine(Paths.BepInExRootPath,"HeadmodGeometry_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));Directory.CreateDirectory(dir);
 foreach(SkinnedMeshRenderer r in UnityEngine.Object.FindObjectsOfType(typeof(SkinnedMeshRenderer))){if(r==null||r.sharedMesh==null||r.name!="cf_O_face")continue;try{Dump(dir,r);}catch(Exception e){Logger.LogError(e);}}
 string reference=Path.Combine(Paths.ConfigPath,"HeadmodCompatibility.ReferenceMesh.bin");if(File.Exists(reference))File.Copy(reference,Path.Combine(dir,"ReferenceMesh.bin"));Logger.LogInfo("Geometry report saved: "+dir);}
 void Dump(string dir,SkinnedMeshRenderer r){Mesh m=r.sharedMesh;string prefix=Path.Combine(dir,r.GetInstanceID().ToString());Vector3[] v=m.vertices;BoneWeight[] b=m.boneWeights;Transform[] bones=r.bones;Matrix4x4[] binds=m.bindposes;
 using(StreamWriter w=new StreamWriter(prefix+"_vertices.csv")){w.WriteLine("index,x,y,z,b0,w0,b1,w1,b2,w2,b3,w3");for(int i=0;i<v.Length;i++){BoneWeight q=i<b.Length?b[i]:new BoneWeight();w.WriteLine(i+","+V(v[i])+","+q.boneIndex0+","+F(q.weight0)+","+q.boneIndex1+","+F(q.weight1)+","+q.boneIndex2+","+F(q.weight2)+","+q.boneIndex3+","+F(q.weight3));}}
 using(StreamWriter w=new StreamWriter(prefix+"_bones.txt")){w.WriteLine("mesh="+m.name+" accepted="+EvaanCompatibility.IsEvaanSkin(r));for(int i=0;i<bones.Length;i++){w.WriteLine(i+" "+(bones[i]==null?"null":bones[i].name));if(bones[i]!=null){Matrix4x4 a=bones[i].localToWorldMatrix;for(int j=0;j<4;j++)for(int k=0;k<4;k++)w.Write(F(a[j,k])+" ");w.WriteLine();}if(i<binds.Length){for(int j=0;j<4;j++)for(int k=0;k<4;k++)w.Write(F(binds[i][j,k])+" ");w.WriteLine();}}}
 using(StreamWriter w=new StreamWriter(prefix+"_triangles.csv")){w.WriteLine("a,b,c");int[] t=m.triangles;for(int i=0;i+2<t.Length;i+=3)w.WriteLine(t[i]+","+t[i+1]+","+t[i+2]);}
 using(StreamWriter w=new StreamWriter(prefix+"_mouthshapes.csv")){w.WriteLine("shape,frame,frameWeight,currentWeight,index,dx,dy,dz");Vector3[] d=new Vector3[v.Length],n=new Vector3[v.Length],t=new Vector3[v.Length];for(int s=0;s<m.blendShapeCount;s++){string name=m.GetBlendShapeName(s);if(!name.StartsWith("face.M_",StringComparison.OrdinalIgnoreCase)&&name.IndexOf("kuti",StringComparison.OrdinalIgnoreCase)<0)continue;for(int f=0;f<m.GetBlendShapeFrameCount(s);f++){m.GetBlendShapeFrameVertices(s,f,d,n,t);for(int i=0;i<d.Length;i++)if(d[i].sqrMagnitude>1e-16f)w.WriteLine(name+","+f+","+F(m.GetBlendShapeFrameWeight(s,f))+","+F(r.GetBlendShapeWeight(s))+","+i+","+V(d[i]));}}}
 }
}
