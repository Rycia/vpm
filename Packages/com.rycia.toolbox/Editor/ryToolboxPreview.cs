using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rycia.Toolbox
{
    internal sealed class ModelView : IDisposable
    {
        PreviewRenderUtility preview;
        readonly List<Mesh> meshes=new();
        Mesh owned;
        Material material;
        Bounds bounds;
        float yaw,pitch,zoom;
        Vector2 pan;
        bool wire,spin;
        double last;
        public bool Ready => preview!=null;
        public void Reset()
        {
            yaw=-15; pitch=10; zoom=1; pan=Vector2.zero;
        }
        void Prepare()
        {
            if (meshes.Count==0) throw new InvalidDataException();
            bounds=meshes[0].bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
            if (!(bounds.size.magnitude>1e-7f && bounds.size.magnitude<1e10f)) throw new InvalidDataException();
            var shader=Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
            if (shader==null) throw new InvalidOperationException();
            material=new Material(shader){ hideFlags=HideFlags.HideAndDontSave,color=new Color(.76f,.79f,.85f) };
            preview=new PreviewRenderUtility();
            preview.camera.fieldOfView=32;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;
            preview.camera.backgroundColor=new Color(.155f,.16f,.18f);
            preview.lights[0].intensity=1.2f;
            preview.lights[0].transform.rotation=Quaternion.Euler(38,28,0);
            preview.lights[1].intensity=.85f;
            preview.lights[1].transform.rotation=Quaternion.Euler(329,218,0);
            preview.ambientColor=new Color(.4f,.4f,.4f);
            last=EditorApplication.timeSinceStartup;
            Reset();
        }
        public void FromGeometry(Geometry geometry)
        {
            Dispose();
            var vertices=new Vector3[geometry.points.Count/3];
            for (int i=0;i<vertices.Length;i++)
                vertices[i]=new Vector3(geometry.points[3*i],geometry.points[3*i+1],geometry.points[3*i+2]);
            owned=new Mesh { hideFlags=HideFlags.HideAndDontSave, indexFormat=IndexFormat.UInt32, vertices=vertices };
            owned.SetTriangles(geometry.triangles,0);
            owned.RecalculateNormals(); owned.RecalculateBounds();
            meshes.Add(owned);
            Prepare();
        }
        public void Imported(string path,Limits limits)
        {
            Dispose();
            if (!(AssetImporter.GetAtPath(path) is ModelImporter) || !File.Exists(path) ||
                new FileInfo(path).Length>Math.Min(limits.memoryMB/4,limits.fileMB)*1048576L) throw new InvalidDataException();
            long vertices=0,indices=0;
            var imported=AssetDatabase.LoadAllAssetsAtPath(path);
            foreach (var mesh in imported.OfType<Mesh>())
            {
                vertices+=mesh.vertexCount;
                if (mesh.subMeshCount>256) throw new InvalidDataException();
                for (int i=0;i<mesh.subMeshCount;i++) indices+=mesh.GetIndexCount(i);
                if (meshes.Count>=limits.objects || vertices>limits.vertices || indices>limits.vertices*12L ||
                    vertices*96+indices*4>limits.memoryMB*1048576L) throw new InvalidDataException();
                meshes.Add(mesh);
            }
            Prepare();
            // A single embedded Standard material can safely supply its tint and optional albedo.
            // Never bind a creator's shader or change the original material.
            var materials=imported.OfType<Material>().ToArray();
            if (materials.Length==1 && materials[0].shader==material.shader && materials[0].HasProperty("_Color"))
            {
                material.color=materials[0].GetColor("_Color");
                if (materials[0].HasProperty("_MainTex") && materials[0].GetTexture("_MainTex") is Texture2D albedo &&
                    albedo.width<=limits.texture && albedo.height<=limits.texture &&
                    (long)albedo.width*albedo.height*8+vertices*96+indices*4<=limits.memoryMB*1048576L)
                    material.mainTexture=albedo;
            }
        }
        public bool Draw(Rect rect)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reset")) Reset();
                wire=GUILayout.Toggle(wire,new GUIContent("Wireframe","Show mesh edges to inspect the geometry."),EditorStyles.miniButton);
                spin=GUILayout.Toggle(spin,new GUIContent("Turntable","Rotate the 3D preview automatically."),EditorStyles.miniButton);
            }
            var e=Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type==EventType.ScrollWheel) { zoom=Mathf.Clamp(zoom*Mathf.Exp(e.delta.y*.07f),.15f,6); e.Use(); }
                if (e.type==EventType.MouseDrag)
                {
                    if (e.button==0 && !e.shift) { yaw+=e.delta.x*.6f; pitch=Mathf.Clamp(pitch+e.delta.y*.55f,-89,89); }
                    else pan+=e.delta/rect.height;
                    e.Use();
                }
            }
            if (e.type!=EventType.Repaint || rect.width<5 || rect.height<5) return spin;
            double time=EditorApplication.timeSinceStartup;
            if (spin) yaw+=(float)Math.Min(.1,time-last)*22;
            last=time;
            preview.BeginPreview(rect,GUIStyle.none);
            bool old=GL.wireframe;
            Texture texture;
            try
            {
                float distance=2.05f*zoom*Mathf.Max(1,rect.height/rect.width);
                preview.camera.transform.position=new Vector3(0,0,-distance);
                preview.camera.nearClipPlane=.01f;
                preview.camera.farClipPlane=distance+4;
                var rotation=Quaternion.Euler(pitch,yaw,0);
                float scale=1/bounds.size.magnitude;
                var offset=new Vector3(pan.x,-pan.y,0)*distance*.58f-rotation*bounds.center*scale;
                var matrix=Matrix4x4.TRS(offset,rotation,Vector3.one*scale);
                foreach (var mesh in meshes)
                    for (int i=0;i<mesh.subMeshCount;i++) preview.DrawMesh(mesh,matrix,material,i);
                GL.wireframe=wire;
                preview.Render();
            }
            finally { GL.wireframe=old; texture=preview.EndPreview(); }
            GUI.DrawTexture(rect,texture,ScaleMode.StretchToFill,false);
            return spin;
        }
        public void Dispose()
        {
            preview?.Cleanup(); preview=null;
            meshes.Clear();
            if (owned!=null) UnityEngine.Object.DestroyImmediate(owned);
            if (material!=null) UnityEngine.Object.DestroyImmediate(material);
            owned=null; material=null; spin=false;
        }
    }

    public sealed partial class ryToolbox
    {
        string previewMessage="";
        void ProjectPreview(string path)
        {
            try { viewer.Imported(path,settings.limits); previewMessage="Showing the project’s imported mesh. Its version may differ from the package."; }
            catch { viewer.Dispose(); previewMessage=Unsupported; }
        }
        const string Unsupported="Preview unavailable. This model is unsupported, malformed or exceeds the configured limits. Use the image gallery instead.";
        void Generate(Package pkg,Member member,string local=null)
        {
            var product=page;
            viewer.Dispose();
            previewMessage="";
            var limits=settings.limits;
            Begin("Reading static model geometry",token=>
            {
                try
                {
                    string path=local ?? member.path;
                    if (local!=null && (!Words.Local(local) || new FileInfo(local).Length>Math.Min(limits.fileMB,limits.memoryMB/3)*1048576L)) throw new InvalidDataException();
                    var bytes=local==null ? Archive.Model(pkg,member,limits,token) : File.ReadAllBytes(local);
                    var geometry=Geometry.Parse(bytes,path,limits,token);
                    return ()=>
                    {
                        if (page!=product) return;
                        try { viewer.FromGeometry(geometry); }
                        catch { viewer.Dispose(); previewMessage=Unsupported; }
                    };
                }
                catch (OperationCanceledException) { throw; }
                catch { return ()=> { if (page==product) previewMessage=Unsupported; }; }
            });
        }
        void ModelRow(string path,string action,Action run,string installed=null)
        {
            using var row=new EditorGUILayout.HorizontalScope();
            if (Button(action,path,95)) run();
            float room=position.width-(installed==null?195:302);
            GUILayout.Label(new GUIContent(FitLabel(Path.GetFileName(path),EditorStyles.label,room),path),
                EditorStyles.label,GUILayout.MinWidth(1));
            GUILayout.FlexibleSpace();
            if (installed!=null && Button("Project mesh","Show the imported mesh, which may be a different version",100))
                ProjectPreview(installed);
        }

        void PreviewGUI()
        {
            GUILayout.Label("Mesh only. Preview uses neutral lighting and materials without poses, transforms or prefab behaviour.",EditorStyles.wordWrappedMiniLabel);
            Text(previewMessage);
            if (viewer.Ready)
            {
                var rect=GUILayoutUtility.GetRect(100,10000,275,420);
                try { if (viewer.Draw(rect)) Repaint(); }
                catch (ExitGUIException) { throw; }
                catch { viewer.Dispose(); previewMessage=Unsupported; }
                Text("Drag to orbit, Shift-drag to pan and scroll to zoom.");
            }
            int count=0;
            using var disabled=new EditorGUI.DisabledScope(Busy);
            foreach (var part in page.parts)
            {
                foreach (var path in new[]{part.Resolve(part.data.model)}.Concat(part.files).Distinct(Words.CI)
                    .Where(f=>Regex.IsMatch(f,@"(?i)\.(obj|fbx)$") && File.Exists(f)).Take(40))
                {
                    count++;
                    ModelRow(path,"Generate",()=>Generate(null,null,path));
                }
            }
            foreach (var p in page.packages)
            {
                if (p.inspection==null)
                {
                    ModelRow(p.path,"Inspect models",()=>Queue(new[]{p},false));
                    continue;
                }
                var models=p.inspection.files.Where(m=>m.Model).OrderByDescending(m=>m.path==page.Data.model).ToList();
                // Use only mesh references in serialized prefab text. Never load or instantiate the prefab itself.
                var prefabs=p.inspection.files.Where(m=>m.path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)).ToList();
                if (prefabs.Count>0 && Fold("prefabs"+p.path,"Prefab mesh references  ·  "+Path.GetFileName(p.path)))
                {
                    foreach (var prefab in prefabs.Take(40))
                    {
                        if (!Fold("prefab"+p.path+prefab.guid,Path.GetFileName(prefab.path))) continue;
                        int hits=0;
                        foreach (string id in prefab.references.Take(128))
                        {
                            var model=models.FirstOrDefault(m=>m.guid==id);
                            if (model!=null)
                            {
                                hits++;
                                ModelRow(model.path,"Generate",()=>Generate(p,model));
                            }
                            else
                            {
                                string projectPath=AssetDatabase.GUIDToAssetPath(id);
                                if (string.IsNullOrEmpty(projectPath) || !Regex.IsMatch(projectPath,@"(?i)\.(obj|fbx)$")) continue;
                                hits++;
                                ModelRow(projectPath,"Project mesh",()=>ProjectPreview(projectPath));
                            }
                        }
                        if (hits==0) Text("No supported mesh reference was found in the inspected portion of this prefab.");
                    }
                }
                if (models.Count==0) continue;
                GUILayout.Label(Path.GetFileName(p.path),EditorStyles.wordWrappedLabel);
                foreach (var model in models.Take(60))
                {
                    count++;
                    string installed=AssetDatabase.GUIDToAssetPath(model.guid);
                    ModelRow(model.path,"Generate",()=>Generate(p,model),string.IsNullOrEmpty(installed)?null:installed);
                }
            }
            if (count==0) Text("Inspect a package or choose an OBJ or binary FBX in Edit Mode. Prefab-only archives cannot be rendered directly.");
        }
    }
}
