using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace Rycia.Toolbox
{
    internal sealed class ToolboxPlayer : EditorWindow
    {
        Tutorial source;
        string id,problem="";
        Scene scene;
        VideoPlayer video;
        AudioSource output;
        AudioListener previewListener;
        double nextListenerCheck;
        double lastBrowserOpen;
        string identity;
        YouTubeSession youtube;
        readonly List<string> tracks=new();
        internal List<Cue> cues=new();
        int track;
        bool subtitles=true;
        float volume=.75f;
        bool audioMuted, preparing, resumePlayback=true;
        ushort audioIndex;
        string[] audioLabels=Array.Empty<string>();
        double resumeTime;
        double last;
        readonly MediaView view=new();
        bool spaceDown,pressed,dragged;
        Vector2 pressPoint;
        ToolboxTranscript transcript;
        internal double Current=>youtube?.Time ?? (video!=null && video.isPrepared && video.time>=0 ? video.time:0);
        double Duration=>youtube?.Duration ?? (video!=null && video.isPrepared && video.length>0 ? video.length:0);
        public static void Open(Tutorial item)
        {
            string key=Media.VideoIdentity(item.url);
            if (key!="")
                foreach (var open in Resources.FindObjectsOfTypeAll<ToolboxPlayer>())
                    if (open.source!=null && open.identity==key)
                    {
                        open.Focus();
                        open.Repaint();
                        return;
                    }
            var window=CreateInstance<ToolboxPlayer>();
            window.identity=key;
            window.titleContent=new GUIContent("Video · "+item.title);
            window.minSize=new Vector2(390,275);
            window.source=item;
            window.id=Media.YouTube(item.url);
            window.Show();
            window.LoadMedia();
        }
        void LoadMedia()
        {
            try
            {
                foreach (var path in Media.Tracks(source).Distinct(Words.CI)) tracks.Add(path);
                if (tracks.Count>0) LoadTrack(0);
            }
            catch { problem="Could not read associated subtitle files."; }
            if (id!=null)
            {
                try { youtube=new YouTubeSession(id); OpenBrowser(); }
                catch { problem="Browser synchronization unavailable. Use Open on YouTube."; }
                return;
            }
            if (!Media.Remote(source.url) && (!Words.Local(source.url) || !Media.Video(source.url) || !File.Exists(source.url)))
            { problem="Video is missing or unsupported."; return; }
            try
            {
                scene=EditorSceneManager.NewPreviewScene();
                var go=EditorUtility.CreateGameObjectWithHideFlags("Toolbox video",HideFlags.HideAndDontSave);
                SceneManager.MoveGameObjectToScene(go,scene);
                video=go.AddComponent<VideoPlayer>();
                video.playOnAwake=false;
                video.source=VideoSource.Url; video.url=new Uri(source.url).AbsoluteUri;
                video.renderMode=VideoRenderMode.APIOnly;
                // Route the selected track into Unity's current output, entirely in the preview scene.
                output=go.AddComponent<AudioSource>();
                output.playOnAwake=false;
                output.spatialBlend=0;
                output.dopplerLevel=0;
                output.bypassReverbZones=true;
                output.priority=0;
                video.audioOutputMode=VideoAudioOutputMode.AudioSource;
                video.prepareCompleted+=Prepared;
                video.errorReceived+=VideoError;
                PrepareTrack();
            }
            catch { problem="Unable to create a video preview. Try the system player."; }
        }
        void CheckListener()
        {
            // Some avatar projects have no active camera/listener. Only supply our own
            // while needed, and leave every project listener and mixer setting alone.
            if (output==null) return;
            nextListenerCheck=EditorApplication.timeSinceStartup+1;
            bool hasListener=Resources.FindObjectsOfTypeAll<AudioListener>().Any(listener=>
                listener!=previewListener && listener.enabled && listener.gameObject.activeInHierarchy &&
                listener.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(listener));
            if (!hasListener && previewListener==null)
                previewListener=output.gameObject.AddComponent<AudioListener>();
            if (previewListener!=null && previewListener.enabled==hasListener)
                previewListener.enabled=!hasListener;
        }
        void OpenBrowser()
        {
            lastBrowserOpen=EditorApplication.timeSinceStartup;
            Application.OpenURL(youtube.Address);
        }
        void PrepareTrack()
        {
            // URL sources do not report the track count until prepared. Reserve and enable
            // the chosen track before decoding starts, and never mix multiple languages.
            video.controlledAudioTrackCount=(ushort)(audioIndex+1);
            for (ushort i=0;i<=audioIndex;i++) video.EnableAudioTrack(i,i==audioIndex);
            video.SetTargetAudioSource(audioIndex,output);
            ApplyAudio();
            preparing=true;
            try { video.Prepare(); }
            catch { preparing=false; problem="Could not prepare this video track. Try the system player."; }
        }
        void Prepared(VideoPlayer player)
        {
            preparing=false;
            int count=Math.Min((int)player.audioTrackCount,VideoPlayer.controlledAudioTrackMaxCount);
            audioLabels=new string[count];
            for (ushort i=0;i<count;i++)
            {
                string language=player.GetAudioLanguageCode(i);
                audioLabels[i]="Track "+(i+1)+(string.IsNullOrEmpty(language) || language=="und" ? "" : " · "+language);
            }
            if (audioIndex<count)
            {
                CheckListener();
                if (!player.IsAudioTrackEnabled(audioIndex)) player.EnableAudioTrack(audioIndex,true);
                if (player.GetTargetAudioSource(audioIndex)!=output) player.SetTargetAudioSource(audioIndex,output);
                ApplyAudio();
            }
            if (resumeTime>0 && player.canSetTime) player.time=resumeTime;
            if (resumePlayback) player.Play();
            Repaint();
        }
        void ApplyAudio()
        {
            if (output==null) return;
            output.mute=audioMuted;
            output.volume=volume;
        }
        void AudioControls()
        {
            if (video==null || !video.isPrepared || preparing) return;
            if (audioIndex>=audioLabels.Length)
            {
                GUILayout.Label(new GUIContent("No audio","Unity found no playable audio track. Try System player if the file has sound."),EditorStyles.miniLabel,GUILayout.ExpandWidth(false));
                return;
            }
            if (audioLabels.Length>1)
            {
                int selected=EditorGUILayout.Popup(audioIndex,audioLabels,GUILayout.Width(position.width<520?64:105));
                ryToolbox.Hover("Switch the audio track and resume from the current time.");
                if (selected!=audioIndex)
                {
                    resumeTime=Current;
                    resumePlayback=video.isPlaying;
                    video.Stop();
                    video.SetTargetAudioSource(audioIndex,null);
                    audioIndex=(ushort)selected;
                    PrepareTrack();
                    GUIUtility.ExitGUI();
                }
            }
            if (GUILayout.Button(audioMuted?"Unmute":"Mute",GUILayout.Width(58)))
            {
                audioMuted=!audioMuted;
                if (!audioMuted && volume<=0) volume=.75f;
                ApplyAudio();
            }
            if (output!=null)
            {
                EditorGUI.BeginChangeCheck();
                float next=GUILayout.HorizontalSlider(volume,0,1,GUILayout.Width(Mathf.Clamp(position.width*.14f,56,100)));
                ryToolbox.Hover("Adjust the volume for this video.");
                if (EditorGUI.EndChangeCheck())
                {
                    volume=next;
                    audioMuted=volume<=0;
                    ApplyAudio();
                }
                if (position.width>=560) GUILayout.Label(Mathf.RoundToInt(volume*100)+"%",EditorStyles.miniLabel,GUILayout.Width(36));
            }
        }
        void VideoError(VideoPlayer player,string reason) { preparing=false; problem="Playback failed. This file may need a different Windows codec. Try the system player."; Repaint(); }
        void OnDisable()
        {
            youtube?.Dispose(); youtube=null;
            if (video!=null)
            {
                video.errorReceived-=VideoError; video.prepareCompleted-=Prepared;
                video.Stop(); DestroyImmediate(video.gameObject);
            }
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            if (transcript!=null) transcript.Close();
        }
        void Update()
        {
            if (source==null || EditorApplication.timeSinceStartup-last<.033) return;
            last=EditorApplication.timeSinceStartup;
            if (video!=null && (video.isPlaying || preparing)) EditorApplication.QueuePlayerLoopUpdate();
            if (output!=null && audioLabels.Length>0 && last>=nextListenerCheck) CheckListener();
            Repaint();
            if (transcript!=null) transcript.Repaint();
        }
        internal void Seek(double time)
        {
            if (youtube!=null) youtube.Seek(time);
            else if (video!=null && video.isPrepared && video.canSetTime) video.time=time;
        }
        bool Ready=>id!=null ? youtube?.Connected==true : video!=null && video.isPrepared && !preparing;
        bool Playing=>youtube?.Playing ?? (video!=null && video.isPlaying);
        void TogglePlayback()
        {
            if (!Ready) return;
            if (youtube!=null) youtube.Pause(Playing);
            else if (video.isPlaying) video.Pause();
            else { ApplyAudio(); video.Play(); }
            Repaint();
        }
        void OnLostFocus()
        {
            spaceDown=false;
            pressed=dragged=false;
        }
        void PlaybackKeys()
        {
            var e=Event.current;
            if (focusedWindow!=this || e.keyCode!=KeyCode.Space) return;
            if (e.type==EventType.KeyUp)
            {
                if (spaceDown) e.Use();
                spaceDown=false;
            }
            else if (e.type==EventType.KeyDown && Ready && !e.alt && !e.control && !e.command && !e.shift)
            {
                if (!spaceDown) TogglePlayback();
                spaceDown=true;
                e.Use();
            }
        }
        void VideoSurface(Rect rect)
        {
            int control=GUIUtility.GetControlID(FocusType.Passive,rect);
            if (GUIUtility.hotControl==control && (!pressed || !Ready || focusedWindow!=this))
            {
                GUIUtility.hotControl=0;
                pressed=dragged=false;
            }
            if (Event.current.type==EventType.Layout || rect.width<=0 || rect.height<=0) return;
            EditorGUI.DrawRect(rect,Color.black);
            var texture=video==null?null:video.texture;
            if (texture==null || texture.width<=0 || texture.height<=0)
            {
                GUI.Label(rect,"Preparing video…",EditorStyles.centeredGreyMiniLabel);
                return;
            }
            float aspect=(float)texture.width/texture.height;
            view.Layout(rect.width,rect.height,aspect);
            var e=Event.current;
            if (focusedWindow==this && Ready)
            {
                bool inside=rect.Contains(e.mousePosition);
                if (inside && GUIUtility.hotControl==0 && e.type==EventType.ScrollWheel && e.delta.y!=0)
                {
                    Vector2 offset=e.mousePosition-rect.center;
                    view.Wheel(e.delta.y,offset.x,offset.y);
                    view.Layout(rect.width,rect.height,aspect);
                    e.Use(); Repaint();
                }
                if (inside && e.type==EventType.MouseDown && e.button==0 && GUIUtility.hotControl==0)
                {
                    GUIUtility.hotControl=control;
                    pressPoint=e.mousePosition;
                    pressed=true;
                    dragged=false;
                    e.Use();
                }
                if (GUIUtility.hotControl==control && e.type==EventType.MouseDrag)
                {
                    if (pressed && (e.mousePosition-pressPoint).sqrMagnitude>9) dragged=true;
                    if (dragged && view.Zoom>1) view.Pan(e.delta.x,e.delta.y);
                    e.Use(); Repaint();
                }
                if (GUIUtility.hotControl==control && e.type==EventType.MouseUp && e.button==0)
                {
                    GUIUtility.hotControl=0;
                    if (pressed && !dragged && inside) TogglePlayback();
                    pressed=dragged=false;
                    e.Use();
                }
            }
            if (e.type!=EventType.Repaint) return;
            var image=new Rect(rect.center.x-view.Width*.5f,rect.center.y-view.Height*.5f,view.Width,view.Height);
            var crop=new Rect(view.X-view.U*.5f,1-view.Y-view.V*.5f,view.U,view.V);
            GUI.DrawTextureWithTexCoords(image,texture,crop,false);
        }
        void Transport()
        {
            using var row=new EditorGUILayout.HorizontalScope();
            using (new EditorGUI.DisabledScope(!Ready))
            {
                if (GUILayout.Button(new GUIContent(Playing?"Pause":"Play","Space or click the video to toggle playback."),GUILayout.Width(54)))
                    TogglePlayback();
                EditorGUI.BeginChangeCheck();
                float next=GUILayout.HorizontalSlider((float)Current,0,Math.Max(.01f,(float)Duration),GUILayout.ExpandWidth(true));
                ryToolbox.Hover("Drag to seek to another point in the video.");
                if (EditorGUI.EndChangeCheck()) Seek(next);
                string time=Media.Time(Current)+" / "+Media.Time(Duration);
                GUILayout.Label(new GUIContent(position.width<500?Media.Time(Current):time,time),EditorStyles.miniLabel,GUILayout.ExpandWidth(false));
            }
            AudioControls();
        }
        void LoadTrack(int index)
        {
            track=index; cues=new List<Cue>();
            try
            {
                string file=tracks[track];
                if (!file.EndsWith(".srt",StringComparison.OrdinalIgnoreCase) && !file.EndsWith(".vtt",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                cues=Cue.Parse(Store.Read(file,4<<20));
                if (cues.Count==0) throw new InvalidDataException();
                problem="";
            }
            catch { problem="Unable to read subtitles. Choose an SRT or WebVTT file in UTF-8."; }
        }
        void OnGUI()
        {
            if (source==null) { GUILayout.Label("Reopen the tutorial from the product gallery."); return; }
            PlaybackKeys();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(source.title,EditorStyles.boldLabel,GUILayout.MinWidth(0),GUILayout.ExpandWidth(true));
                if (id==null)
                {
                    using var disabled=new EditorGUI.DisabledScope(view.Zoom<=1);
                    var fit=new GUIContent(view.Zoom<=1?"Fit":$"{view.Zoom:0.0}×  ·  Fit","Scroll over the focused video to zoom. Drag to pan. Click here to fit.");
                    if (GUILayout.Button(fit,EditorStyles.miniButton,GUILayout.Width(73))) view.Reset();
                }
            }
            if (problem!="") EditorGUILayout.HelpBox(problem,MessageType.Warning);
            if (id!=null)
            {
                EditorGUILayout.HelpBox(youtube?.Connected==true ?
                    "Connected to YouTube. Use CC in the browser. Load a local track below for a synchronized, detachable transcript." :
                    "Start playback in the browser tab. If embedding is disabled, use YouTube’s own player and Show transcript.",MessageType.Info);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (youtube!=null)
                    {
                        using var disabled=new EditorGUI.DisabledScope(youtube.Connected || EditorApplication.timeSinceStartup-lastBrowserOpen<5);
                        if (GUILayout.Button(youtube.Connected?"Player connected":"Open player tab")) OpenBrowser();
                    }
                    if (GUILayout.Button("Open on YouTube")) Application.OpenURL("https://www.youtube.com/watch?v="+id+"&t="+(int)Current+"s");
                }
                GUILayout.FlexibleSpace();
            }
            else
            {
                var rect=GUILayoutUtility.GetRect(100,10000,60,10000,GUILayout.ExpandHeight(true));
                VideoSurface(rect);
            }
            int active=Cue.Index(cues,Current);
            if (subtitles && cues.Count>0)
                GUILayout.Label(active>=0?cues[active].text:"",new GUIStyle(EditorStyles.wordWrappedLabel)
                    {alignment=TextAnchor.MiddleCenter,fontSize=15,fontStyle=FontStyle.Bold},GUILayout.MinHeight(40));
            Transport();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Load captions…"))
                {
                    string path=EditorUtility.OpenFilePanelWithFilters("Load subtitle track","",new[]{"Captions","srt,vtt"});
                    if (path!="") { tracks.AddIfMissing(path); LoadTrack(tracks.IndexOf(path)); }
                }
                subtitles=GUILayout.Toggle(subtitles,new GUIContent("CC","Show or hide captions from the selected subtitle track."),EditorStyles.miniButton,GUILayout.Width(34));
                using (new EditorGUI.DisabledScope(cues.Count==0))
                    if (GUILayout.Button("Pop out transcript"))
                    {
                        if (transcript==null) transcript=CreateInstance<ToolboxTranscript>();
                        transcript.Attach(this);
                    }
                if (Media.Remote(source.url) && GUILayout.Button("Open in browser")) Application.OpenURL(source.url);
                if (id==null && Media.Video(source.url) && Words.Local(source.url) && File.Exists(source.url) && GUILayout.Button("System player"))
                    EditorUtility.OpenWithDefaultApp(source.url);
            }
            if (tracks.Count>0)
            {
                int choice=EditorGUILayout.Popup(track,tracks.Select(path=>ProductLayout.OptionLabel(Path.GetFileName(path))).ToArray());
                ryToolbox.Hover("Choose which subtitle file supplies the captions and transcript.");
                if (choice!=track) LoadTrack(choice);
            }
        }
    }

    internal sealed class ToolboxTranscript : EditorWindow
    {
        ToolboxPlayer player;
        Vector2 scroll;
        bool follow=true;
        string search="";
        List<Cue> source;
        List<int> filtered=new();
        int previous=-1;
        public void Attach(ToolboxPlayer owner)
        {
            player=owner;
            titleContent=new GUIContent("Transcript");
            minSize=new Vector2(320,200);
            Show(); Focus();
        }
        void OnGUI()
        {
            if (player==null) return;
            var cues=player.cues;
            using (new EditorGUILayout.HorizontalScope())
            {
                string query=ryToolbox.Hint(EditorGUILayout.TextField(search,EditorStyles.toolbarSearchField),15,"Search the transcript…","Show matching captions. Select a timecode to seek to that line.");
                follow=GUILayout.Toggle(follow,new GUIContent("Follow","Keep the current caption in view as the video plays."),EditorStyles.miniButton,GUILayout.Width(62));
                if (source!=cues || query!=search)
                {
                    search=query; source=cues; previous=-1; scroll=Vector2.zero;
                    filtered=Enumerable.Range(0,cues.Count).Where(i=>cues[i].text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToList();
                }
            }
            var area=GUILayoutUtility.GetRect(0,10000,0,10000,GUILayout.ExpandHeight(true));
            if (Event.current.type==EventType.Layout) return;
            int active=Cue.Index(cues,player.Current);
            if (follow && active>=0 && previous!=active)
            {
                int row=filtered.BinarySearch(active);
                if (row>=0) scroll.y=Math.Max(0,row*58-area.height*.35f);
            }
            previous=active;
            if (Event.current.type==EventType.ScrollWheel) follow=false;
            float width=Math.Max(200,area.width-18);
            scroll=GUI.BeginScrollView(area,scroll,new Rect(0,0,width,filtered.Count*58));
            var style=new GUIStyle(EditorStyles.wordWrappedLabel){clipping=TextClipping.Clip,alignment=TextAnchor.MiddleLeft};
            for (int i=Math.Max(0,(int)scroll.y/58);i<filtered.Count && i*58<scroll.y+area.height;i++)
            {
                int index=filtered[i]; var cue=cues[index];
                var bounds=new Rect(0,i*58,width,56);
                if (index==active) EditorGUI.DrawRect(bounds,new Color(.18f,.55f,.85f,.32f));
                GUI.Label(new Rect(5,bounds.y+17,66,22),Media.Time(cue.start),EditorStyles.boldLabel);
                GUI.Label(new Rect(73,bounds.y+2,width-80,52),cue.text,style);
                if (GUI.Button(bounds,new GUIContent("",cue.text),GUIStyle.none)) player.Seek(cue.start);
            }
            GUI.EndScrollView();
        }
    }
}
