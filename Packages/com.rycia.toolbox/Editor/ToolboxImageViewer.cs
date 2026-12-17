using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Rycia.Toolbox
{
    internal sealed class ToolboxImageViewer : EditorWindow
    {
        readonly MediaView view=new();
        Texture2D image;
        readonly Thumbnails motion=new();
        string animationFile;
        Limits animationLimits;
        Task<byte[]> pending;
        CancellationTokenSource cancel;
        static readonly SemaphoreSlim decoder=new(1,1);
        string message="Double-click a Toolbox image to view it here.";

        public static void Open(string file,Limits limits,GalleryDownload draft=null,bool gray=false)
        {
            var window=GetWindow<ToolboxImageViewer>();
            window.minSize=new Vector2(290,190);
            window.Focus();
            window.Clear();
            window.titleContent=new GUIContent("Image · "+Path.GetFileName(file));
            window.view.Reset();
            window.wantsMouseMove=true;
            window.wantsMouseEnterLeaveWindow=true;
            window.animationFile=!gray && draft==null && Motion.Candidate(file)?file:null;
            window.animationLimits=limits;
            window.message="Opening image…";
            window.cancel=new CancellationTokenSource();
            var token=window.cancel.Token;
            int edge=SystemInfo.maxTextureSize;
            window.pending=Task.Run(async ()=>{
                // Limit memory use when rapidly switching between large images.
                try
                {
                    await decoder.WaitAsync(token);
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        var pixels=Images.Expand(file,edge,limits,draft);
                        return gray ? Images.Gray(pixels) : pixels;
                    }
                    finally { decoder.Release(); }
                }
                catch { return null; }
            });
            window.Repaint();
        }

        void Clear()
        {
            animationFile=null; motion.Dispose();
            cancel?.Cancel();
            cancel?.Dispose();
            cancel=null;
            pending=null;
            if (image!=null) DestroyImmediate(image);
            image=null;
        }
        void OnDisable()=>Clear();

        void Update()
        {
            if (motion.MotionTick()) Repaint();
            if (pending==null || !pending.IsCompleted) return;
            var bytes=pending.Result;
            pending=null;
            message="Cannot open this image. Check the file and preview limits.";
            if (Images.Valid(bytes,4096))
            {
                try
                {
                    image=new Texture2D(BitConverter.ToInt32(bytes,0),BitConverter.ToInt32(bytes,4),TextureFormat.RGBA32,false)
                        { hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp };
                    image.SetPixelData(bytes,0,8);
                    image.Apply(false,true);
                }
                catch { Clear(); }
            }
            Repaint();
        }

        void OnGUI()
        {
            if (Event.current.type==EventType.MouseMove || Event.current.type==EventType.MouseLeaveWindow) Repaint();
            if (image==null)
            {
                GUI.Label(new Rect(0,0,position.width,position.height),message,EditorStyles.centeredGreyMiniLabel);
                return;
            }
            const float bar=23;
            var area=new Rect(0,bar,position.width,position.height-bar);
            if (area.width<=0 || area.height<=0) return;
            view.Layout(area.width,area.height,(float)image.width/image.height);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar,GUILayout.Height(bar)))
            {
                if (position.width>=420) GUILayout.Label("Scroll to zoom  ·  Drag to pan",EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(view.Zoom<=1))
                    if (GUILayout.Button("−",EditorStyles.toolbarButton,GUILayout.Width(28))) view.Wheel(3,0,0);
                GUILayout.Label($"{view.Zoom:0.00}×",EditorStyles.centeredGreyMiniLabel,GUILayout.Width(54));
                using (new EditorGUI.DisabledScope(view.Zoom>=8))
                    if (GUILayout.Button("+",EditorStyles.toolbarButton,GUILayout.Width(28))) view.Wheel(-3,0,0);
                if (GUILayout.Button("Reset zoom",EditorStyles.toolbarButton,GUILayout.Width(88))) view.Reset();
            }
            var e=Event.current;
            int drag=GUIUtility.GetControlID(FocusType.Passive);
            if (area.Contains(e.mousePosition) && GUIUtility.hotControl==0)
            {
                if (e.type==EventType.ScrollWheel && focusedWindow==this)
                {
                    var offset=e.mousePosition-area.center;
                    view.Wheel(e.delta.y,offset.x,offset.y);
                    e.Use(); Repaint();
                }
                if (e.type==EventType.MouseDown && e.button==0)
                {
                    if (e.clickCount==2) view.Reset();
                    else if (view.Zoom>1) GUIUtility.hotControl=drag;
                    e.Use(); Repaint();
                }
            }
            if (GUIUtility.hotControl==drag)
            {
                if (e.type==EventType.MouseDrag)
                { view.Pan(e.delta.x,e.delta.y); e.Use(); Repaint(); }
                if (e.type==EventType.MouseUp)
                { GUIUtility.hotControl=0; e.Use(); }
            }
            if (view.Zoom>1) EditorGUIUtility.AddCursorRect(area,MouseCursor.Pan);
            if (e.type!=EventType.Repaint) return;
            EditorGUI.DrawRect(area,new Color(.15f,.15f,.15f));
            var frame=new Rect(area.center.x-view.Width*.5f,area.center.y-view.Height*.5f,view.Width,view.Height);
            motion.BeginFrame();
            var current=animationFile!=null && mouseOverWindow==this && frame.Contains(e.mousePosition)
                ?motion.Hover(animationFile,512,animationLimits)??image:image;
            motion.EndFrame();
            GUI.DrawTextureWithTexCoords(frame,current,new Rect(view.X-view.U*.5f,1-view.Y-view.V*.5f,view.U,view.V),true);
        }
    }
}
