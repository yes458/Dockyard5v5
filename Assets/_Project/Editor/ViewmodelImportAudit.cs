using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>Read-only batchmode audit of imported viewmodel FBX files.
    /// Writes viewmodel-import-audit.txt in project root (outside Assets).</summary>
    public static class ViewmodelImportAudit
    {
        static string F(float v){return v.ToString("0.0000",CultureInfo.InvariantCulture);}
        static string V(Vector3 v){return "("+F(v.x)+","+F(v.y)+","+F(v.z)+")";}
        public static void Run()
        {
            string[] paths={
             "Assets/_Project/Models/Viewmodels/Vandal.fbx",
             "Assets/_Project/Models/Viewmodels/Phantom.fbx",
             "Assets/_Project/Models/Viewmodels/Operator.fbx",
             "Assets/_Project/Models/Viewmodels/Ghost.fbx",
             "Assets/_Project/Models/Viewmodels/Sheriff.fbx",
             "Assets/_Project/Models/Viewmodels/Knife.fbx",
             "Assets/_Project/Models/Viewmodels/GloveArms.fbx",
             "Assets/_Project/Resources/ViewmodelTP/Vandal_TP.fbx",
             "Assets/_Project/Resources/ViewmodelTP/Phantom_TP.fbx",
             "Assets/_Project/Resources/ViewmodelTP/Operator_TP.fbx",
             "Assets/_Project/Resources/ViewmodelTP/Ghost_TP.fbx",
             "Assets/_Project/Resources/ViewmodelTP/Sheriff_TP.fbx",
             "Assets/_Project/Resources/ViewmodelTP/Knife_TP.fbx"};
            int[] expected={7612,7992,7996,4352,7544,3992,4968,760,856,1084,1184,1336,948};
            var sb=new StringBuilder(); int problems=0;
            sb.AppendLine("Unity "+Application.unityVersion);
            foreach(string pth in paths) AssetDatabase.ImportAsset(pth, ImportAssetOptions.ForceUpdate);
            for(int i=0;i<paths.Length;i++)
            {
                string path=paths[i];
                var imp=AssetImporter.GetAtPath(path) as ModelImporter;
                var go=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                sb.AppendLine("== "+path);
                if(imp==null||go==null){sb.AppendLine("MISSING importer="+(imp!=null)+" go="+(go!=null));problems++;continue;}
                sb.AppendLine("importer animationType="+imp.animationType+" avatarSetup="+imp.avatarSetup+
                  " importAnimation="+imp.importAnimation+" optimizeGameObjects="+imp.optimizeGameObjects+
                  " preserveHierarchy="+imp.preserveHierarchy+" globalScale="+F(imp.globalScale)+
                  " useFileScale="+imp.useFileScale+" fileScale="+F(imp.fileScale)+
                  " materialImportMode="+imp.materialImportMode+
                  " meshCompression="+imp.meshCompression+" isReadable="+imp.isReadable+
                  " importNormals="+imp.importNormals+" importTangents="+imp.importTangents+
                  " bakeAxisConversion="+imp.bakeAxisConversion);
                sb.AppendLine("root name="+go.name+" pos="+V(go.transform.localPosition)+
                  " euler="+V(go.transform.localEulerAngles)+" scale="+V(go.transform.localScale));
                Transform[] all=go.GetComponentsInChildren<Transform>(true);
                var names=new List<string>(); foreach(var t in all) names.Add(t.name);
                sb.AppendLine("transforms("+all.Length+")="+string.Join(",",names.ToArray()));
                Renderer[] rs=go.GetComponentsInChildren<Renderer>(true);
                int tris=0, submeshes=0; bool colorsOk=true; var matNames=new HashSet<string>();
                foreach(var r in rs){
                    Mesh m=ViewmodelMeshData.MeshOf(r);
                    if(m==null){sb.AppendLine(" renderer "+r.name+" NO MESH");problems++;continue;}
                    int t=ViewmodelMeshData.TriangleCount(m); tris+=t; submeshes+=m.subMeshCount;
                    bool col=m.colors!=null&&m.colors.Length==m.vertexCount; if(!col)colorsOk=false;
                    string mats="";
                    foreach(var mat in r.sharedMaterials){string n=mat==null?"<null>":mat.name;mats+=n+";";matNames.Add(n);}
                    var smr=r as SkinnedMeshRenderer;
                    sb.AppendLine(" renderer "+r.name+" type="+r.GetType().Name+" tris="+t+" verts="+m.vertexCount+
                      " subMesh="+m.subMeshCount+" colors="+col+" boundsC="+V(m.bounds.center)+" boundsS="+V(m.bounds.size)+
                      " mats=["+mats+"]"+(smr!=null?(" bones="+smr.bones.Length+" rootBone="+(smr.rootBone?smr.rootBone.name:"<null>")):"")+
                      " localPos="+V(r.transform.localPosition)+" localEuler="+V(r.transform.localEulerAngles)+" localScale="+V(r.transform.localScale)+
                      " parent="+(r.transform.parent?r.transform.parent.name:"<none>"));
                }
                sb.AppendLine("TOTAL tris="+tris+" expected="+expected[i]+" match="+(tris==expected[i])+
                  " renderers="+rs.Length+" subMeshTotal="+submeshes+" distinctMats="+matNames.Count+" vertexColorsAll="+colorsOk);
                if(tris!=expected[i])problems++;
                // sockets / bones positions relative to root (root at identity in asset)
                string[] want = path.Contains("GloveArms") ? GloveArmRig.AllBoneNames() :
                    new[]{"Muzzle","EjectionPort","MagazineSocket","Grip","Foregrip","ADSPoint","Blade_Tip","Ring","Handle"};
                foreach(string n in want){
                    Transform t=null; foreach(var x in all) if(x.name==n){t=x;break;}
                    if(t==null){ if(path.Contains("GloveArms")||Array.IndexOf(new[]{"Blade_Tip","Ring","Handle"},n)<0||path.Contains("Knife.fbx")){ if(!path.Contains("_TP")){sb.AppendLine(" MISSING_NODE "+n); } } continue; }
                    sb.AppendLine(" node "+n+" worldPos="+V(t.position)+" localPos="+V(t.localPosition)+
                      " euler="+V(t.localEulerAngles)+" scale="+V(t.localScale)+" parent="+(t.parent?t.parent.name:"<none>"));
                }
            }
            sb.AppendLine("PROBLEMS="+problems);
            string outPath=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"viewmodel-import-audit.txt");
            File.WriteAllText(outPath,sb.ToString());
            Debug.Log("[Viewmodels] Import audit written "+outPath+" problems="+problems);
            if(problems>0) Debug.LogError("[Viewmodels] Import audit problems="+problems);
        }
    }
}
