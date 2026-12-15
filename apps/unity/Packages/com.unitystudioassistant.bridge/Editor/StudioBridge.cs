using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;
#if UNITY_6000_5_OR_NEWER
using NativeObjectId = UnityEngine.EntityId;
#else
using NativeObjectId = System.Int32;
#endif

namespace UnityStudioAssistant
{
    [InitializeOnLoad]
    internal static class StudioBridge
    {
        internal static bool AllowEdits, ConfirmEdits = true;
        internal static int Port = 8765;
        internal static string LastError = "";
        internal const string Version = "0.1.1";
        // MCP-facing integers are opaque session handles, not Unity native identifiers.
        // Keep the entire EntityId (64 bits in Unity 6.5+) without casting or hashing it.
        // Only the editor main thread accesses these dictionaries.
        static readonly Dictionary<NativeObjectId, int> handlesByNativeId = new Dictionary<NativeObjectId, int>();
        static readonly Dictionary<int, NativeObjectId> nativeIdsByHandle = new Dictionary<int, NativeObjectId>();
        static int nextHandle;
        static volatile TcpListener listener;
        static string token;
        static Thread worker;
        static readonly ConcurrentQueue<Job> jobs = new ConcurrentQueue<Job>();
        static readonly ConcurrentQueue<JObject> logs = new ConcurrentQueue<JObject>();
        static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string BridgeDir => Path.Combine(Root, "Library", "UnityStudioAssistant");
        static string Descriptor => Path.Combine(BridgeDir, "connection.json");
        internal static bool Running => listener != null;
        static readonly HashSet<string> ReadTools = new HashSet<string> {
            "unity_status","unity_hierarchy","unity_inspect","unity_assets","unity_asset_inspect","unity_console","unity_read_script","unity_screenshot"
        };
        static readonly HashSet<string> Destructive = new HashSet<string> {
            "unity_delete","unity_remove_component","unity_write_script","unity_create_material","unity_import_asset","unity_save_scene","unity_open_scene","unity_undo"
        };
        static readonly HashSet<string> WriteTools = new HashSet<string> {
            "unity_create","unity_instantiate","unity_transform","unity_object","unity_reparent","unity_delete","unity_add_component","unity_remove_component",
            "unity_set_property","unity_material","unity_assign_material","unity_create_material","unity_import_asset","unity_write_script","unity_save_scene","unity_open_scene","unity_play","unity_undo","unity_select"
        };
        static StudioBridge()
        {
            EditorApplication.update += Pump;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            Application.logMessageReceivedThreaded += Log;
        }
        internal static string DefaultProject()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".unity-studio-assistant");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "project.txt");
            File.WriteAllText(file, Root, new UTF8Encoding(false));
            return file;
        }
        internal static void Start()
        {
            if (Running) return;
            try
            {
                if (Port < 1024 || Port > 65535) throw new Exception("Choose a port between 1024 and 65535.");
                var bytes = new byte[32]; using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
                token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
                var newListener = new TcpListener(IPAddress.Loopback, Port);
                newListener.Start(4);
                listener = newListener;
                Directory.CreateDirectory(BridgeDir);
                File.WriteAllText(Descriptor, new JObject {["port"]=Port,["token"]=token}.ToString(Formatting.None), new UTF8Encoding(false));
                var sessionToken = token;
                worker = new Thread(() => Serve(newListener, sessionToken)) { IsBackground = true, Name = "Unity Studio Assistant bridge" };
                worker.Start();
                LastError = "";
            }
            catch(Exception e) { LastError = e.Message; Stop(); }
        }
        internal static void Stop()
        {
            var old = listener;
            listener = null; AllowEdits = false; ConfirmEdits = true;
            handlesByNativeId.Clear(); nativeIdsByHandle.Clear();
            // Do not recycle handles when restarting within the same editor domain.
            if (old == null) return;
            try { old.Stop(); } catch { }
            while(jobs.TryDequeue(out var job)) job.Complete(Error("Bridge stopped."));
            try { if(File.Exists(Descriptor)) File.Delete(Descriptor); } catch { }
            token = null;
        }
        static void Log(string message, string stack, LogType type)
        {
            logs.Enqueue(new JObject {["type"]=type.ToString(),["message"]=Truncate(message,3000),["stack"]=Truncate(stack,3000),["utc"]=DateTime.UtcNow.ToString("o")});
            while(logs.Count > 250) logs.TryDequeue(out _);
        }
        static string Truncate(string s,int max) => s == null ? "" : s.Length <= max ? s : s.Substring(0,max);
        sealed class Job
        {
            public readonly string Tool;
            public readonly JObject Args;
            public readonly DateTime Deadline = DateTime.UtcNow.AddSeconds(115);
            public readonly TcpListener Owner;
            public readonly System.Threading.Tasks.TaskCompletionSource<JObject> Done = new System.Threading.Tasks.TaskCompletionSource<JObject>();
            public Job(string tool,JObject args,TcpListener owner) { Tool=tool; Args=args; Owner=owner; }
            public void Complete(JObject data) => Done.TrySetResult(data);
        }
        static JObject Error(string message) => new JObject {["ok"]=false,["error"]=message};
        static JObject Success(JToken data) => new JObject {["ok"]=true,["result"]=data};
        static void Serve(TcpListener owner, string secret)
        {
            while (listener == owner)
            {
                try
                {
                    using (var client = owner.AcceptTcpClient())
                    {
                        client.ReceiveTimeout=4000; client.SendTimeout=10000;
                        using(var stream=client.GetStream())
                        {
                            try
                            {
                                var request=ReadRequest(stream,secret);
                                var job=new Job((string)request["tool"],request["arguments"] as JObject ?? new JObject(),owner);
                                if(listener != owner) throw new Exception("Bridge stopped.");
                                jobs.Enqueue(job);
                                JObject reply=job.Done.Task.Wait(TimeSpan.FromSeconds(120)) ? job.Done.Task.Result : Error("Unity did not respond before the deadline. Check the Editor and inspect before retrying.");
                                Send(stream,reply);
                            }
                            catch(Exception e) { try { Send(stream,Error(e.Message)); } catch { } }
                        }
                    }
                }
                catch(SocketException) { if(listener!=owner) return; }
                catch(ObjectDisposedException) { return; }
                catch(Exception) { if(listener!=owner) return; }
            }
        }
        static JObject ReadRequest(NetworkStream stream,string secret)
        {
            var header = new List<byte>(); int b;
            while((b=stream.ReadByte())!=-1)
            {
                header.Add((byte)b);
                if(header.Count>16384) throw new Exception("Header too large.");
                int n=header.Count;
                if(n>=4 && header[n-4]==13 && header[n-3]==10 && header[n-2]==13 && header[n-1]==10) break;
            }
            var lines=Encoding.ASCII.GetString(header.ToArray()).Split(new[]{"\r\n"},StringSplitOptions.None);
            if(lines.Length<2 || !(lines[0]=="POST /rpc HTTP/1.1" || lines[0]=="POST /rpc HTTP/1.0")) throw new Exception("Only POST /rpc is allowed.");
            var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var line in lines.Skip(1))
            {
                if(string.IsNullOrEmpty(line)) continue;
                int colon=line.IndexOf(':');
                if(colon<=0 || fields.ContainsKey(line.Substring(0,colon).Trim())) throw new Exception("Malformed headers.");
                fields[line.Substring(0,colon).Trim()]=line.Substring(colon+1).Trim();
            }
            if(fields.ContainsKey("Origin") || fields.ContainsKey("Transfer-Encoding")) throw new Exception("Browser or chunked requests are not accepted.");
            if(!fields.TryGetValue("Authorization",out var auth) || !FixedEquals(auth,"Bearer "+secret)) throw new Exception("Unauthorized local client.");
            if(!fields.TryGetValue("Content-Length",out var count) || !int.TryParse(count,out int nbytes) || nbytes<=0 || nbytes>4*1024*1024)
                throw new Exception("Invalid content length.");
            byte[] body=new byte[nbytes]; int read=0;
            while(read<nbytes) { int got=stream.Read(body,read,nbytes-read); if(got==0) throw new Exception("Incomplete request."); read+=got; }
            return JObject.Parse(new UTF8Encoding(false,true).GetString(body));
        }
        static bool FixedEquals(string a,string b)
        {
            if(a.Length!=b.Length) return false;
            int diff=0; for(int i=0;i<a.Length;i++) diff|=a[i]^b[i]; return diff==0;
        }
        static void Send(NetworkStream stream,JObject reply)
        {
            byte[] body=Encoding.UTF8.GetBytes(reply.ToString(Formatting.None));
            var header=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: "+body.Length+"\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");
            stream.Write(header,0,header.Length); stream.Write(body,0,body.Length);
        }
        static void Pump()
        {
            if(!jobs.TryDequeue(out var job)) return;
            try
            {
                CheckLive(job);
                bool write=WriteTools.Contains(job.Tool);
                if(!write && !ReadTools.Contains(job.Tool)) throw new Exception("Unknown tool.");
                if(write)
                {
                    if(!AllowEdits) throw new Exception("Enable editing in the Unity Studio Assistant window.");
                    if(EditorApplication.isCompiling || EditorApplication.isUpdating) throw new Exception("Unity is compiling or importing. Try again after it completes.");
                    if(EditorApplication.isPlayingOrWillChangePlaymode && job.Tool!="unity_play" && job.Tool!="unity_select") throw new Exception("Stop Play Mode before editing.");
                    if(ConfirmEdits || Destructive.Contains(job.Tool))
                    {
                        var preview=job.Args.DeepClone() as JObject;
                        if(job.Tool=="unity_write_script") preview["content"]=Truncate((string)preview["content"],1800);
                        if(!EditorUtility.DisplayDialog("Unity Studio Assistant — approve action",job.Tool+"\n\n"+Truncate(preview.ToString(),2500),"Approve","Deny"))
                            throw new Exception("User denied this operation.");
                    }
                    CheckLive(job);
                    if(!AllowEdits) throw new Exception("Editing is no longer enabled.");
                }
                job.Complete(Success(Dispatch(job.Tool,job.Args)));
            }
            catch(Exception e) { job.Complete(Error(e.Message)); }
        }
        static void CheckLive(Job job)
        {
            if(listener==null || job.Owner!=listener || DateTime.UtcNow>job.Deadline) throw new Exception("Request expired or bridge stopped.");
        }
        static JObject Obj(params object[] entries)
        {
            var r=new JObject();
            for(int i=0;i<entries.Length;i+=2) r[(string)entries[i]]=entries[i+1]==null?JValue.CreateNull():JToken.FromObject(entries[i+1]);
            return r;
        }
        static JArray Vec(Vector3 v)=>new JArray(v.x,v.y,v.z);
        static Vector3 Vector(JToken x)
        {
            if(!(x is JArray a) || a.Count!=3) throw new Exception("Expected three numbers.");
            return new Vector3(Number(a[0]),Number(a[1]),Number(a[2]));
        }
        static float Number(JToken x)
        {
            float v=(float)x; if(float.IsNaN(v)||float.IsInfinity(v)) throw new Exception("Number must be finite."); return v;
        }
        static int Int(JObject a,string key,int fallback=0)=>(int?)a[key]??fallback;
        static string Str(JObject a,string key)
        {
            var s=(string)a[key]; if(string.IsNullOrWhiteSpace(s)) throw new Exception("Missing "+key); return s;
        }
        static int Limit(JObject a,int fallback=100,int max=500)=>Mathf.Clamp(Int(a,"limit",fallback),1,max);
        static NativeObjectId NativeId(Object o)
        {
#if UNITY_6000_5_OR_NEWER
            return o.GetEntityId();
#else
            return o.GetInstanceID();
#endif
        }
        static NativeObjectId NativeReferenceId(SerializedProperty p)
        {
#if UNITY_6000_5_OR_NEWER
            return p.objectReferenceEntityIdValue;
#else
            return p.objectReferenceInstanceIDValue;
#endif
        }
        static bool IsNone(NativeObjectId id)
        {
#if UNITY_6000_5_OR_NEWER
            return id == EntityId.None;
#else
            return id == 0;
#endif
        }
        static int RegisterHandle(NativeObjectId nativeId)
        {
            if(IsNone(nativeId)) return 0;
            if(handlesByNativeId.TryGetValue(nativeId, out var existing)) return existing;
            int handle = checked(++nextHandle);
            handlesByNativeId.Add(nativeId, handle);
            nativeIdsByHandle.Add(handle, nativeId);
            return handle;
        }
        static int ObjectHandle(Object o) => o ? RegisterHandle(NativeId(o)) : 0;
        static Object Find(int id)
        {
            if(!nativeIdsByHandle.TryGetValue(id, out var nativeId))
                throw new Exception("Unknown object handle. Refresh hierarchy or assets.");
#if UNITY_6000_5_OR_NEWER
            var o = EditorUtility.EntityIdToObject(nativeId);
#else
            var o = EditorUtility.InstanceIDToObject(nativeId);
#endif
            if(!o) throw new Exception("Object ID not present. Refresh hierarchy or assets.");
            return o;
        }
        static GameObject SceneObject(int id)
        {
            var go=Find(id) as GameObject;
            if(!go || EditorUtility.IsPersistent(go) || !go.scene.IsValid() || !go.scene.isLoaded || EditorSceneManager.IsPreviewScene(go.scene))
                throw new Exception("Expected a loaded scene GameObject.");
            return go;
        }
        static Component SceneComponent(int id)
        {
            var c=Find(id) as Component;
            if(!c) throw new Exception("Expected a component ID.");
            SceneObject(ObjectHandle(c.gameObject)); return c;
        }
        static void Changed(Object o)
        {
            if(o is GameObject g && g.scene.IsValid()) EditorSceneManager.MarkSceneDirty(g.scene);
            else if(o is Component c && c.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
            else EditorUtility.SetDirty(o);
            if(PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }
        static void Parent(GameObject go,int id)
        {
            if(id==0) Undo.SetTransformParent(go.transform,null,"Unity Assistant: reparent");
            else
            {
                var parent=SceneObject(id);
                if(parent==go || parent.transform.IsChildOf(go.transform)) throw new Exception("Cannot create cyclic hierarchy.");
                Undo.SetTransformParent(go.transform,parent.transform,"Unity Assistant: reparent");
            }
        }
        static JObject Describe(GameObject go)
        {
            var t=go.transform;
            return Obj("id",ObjectHandle(go),"name",go.name,"scene",go.scene.path,"parent_id",t.parent?ObjectHandle(t.parent.gameObject):0,
                "active",go.activeSelf,"position",Vec(t.localPosition),"rotation",Vec(t.localEulerAngles),"scale",Vec(t.localScale),
                "components",new JArray(go.GetComponents<Component>().Select(c=>c?Obj("id",ObjectHandle(c),"type",c.GetType().FullName):Obj("type","Missing Script"))));
        }
        static IEnumerable<GameObject> Walk(GameObject go)
        {
            yield return go; foreach(Transform child in go.transform) foreach(var n in Walk(child.gameObject)) yield return n;
        }
        static IEnumerable<GameObject> AllObjects()
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var s=SceneManager.GetSceneAt(i);
                if(s.isLoaded && !EditorSceneManager.IsPreviewScene(s)) foreach(var root in s.GetRootGameObjects()) foreach(var n in Walk(root)) yield return n;
            }
        }
        static string AssetPath(JObject a,string key="path")
        {
            var p=Str(a,key).Replace('\\','/');
            if(!p.StartsWith("Assets/",StringComparison.Ordinal) || p.Split('/').Any(s=>s==".."||s=="."||s.Length==0)) throw new Exception("Only project-relative Assets/ paths are permitted.");
            return p;
        }
        static string ScriptFull(string relative)
        {
            if(!relative.EndsWith(".cs",StringComparison.OrdinalIgnoreCase)) throw new Exception("Only .cs files are supported.");
            return AssetFull(relative);
        }
        static string AssetFull(string relative)
        {
            string current=Root;
            foreach(string piece in relative.Split('/'))
            {
                current=Path.Combine(current,piece);
                if((File.Exists(current)||Directory.Exists(current)) && (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                    throw new Exception("Symlink/reparse paths are not permitted.");
            }
            var full=Path.GetFullPath(current);
            if(!full.StartsWith(Application.dataPath+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new Exception("Path escapes Assets.");
            return full;
        }
        static string Hash(byte[] bytes)
        {
            using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        static JToken ReadProp(SerializedProperty p)
        {
            switch(p.propertyType)
            {
                case SerializedPropertyType.Integer:return new JValue(p.longValue);
                case SerializedPropertyType.Float:return new JValue(p.doubleValue);
                case SerializedPropertyType.Boolean:return new JValue(p.boolValue);
                case SerializedPropertyType.String:return new JValue(Truncate(p.stringValue,1000));
                case SerializedPropertyType.Enum:return new JValue(p.enumValueIndex);
                case SerializedPropertyType.Vector2:return new JArray(p.vector2Value.x,p.vector2Value.y);
                case SerializedPropertyType.Vector3:return Vec(p.vector3Value);
                case SerializedPropertyType.Vector4:var v=p.vector4Value; return new JArray(v.x,v.y,v.z,v.w);
                case SerializedPropertyType.Color:var c=p.colorValue; return new JArray(c.r,c.g,c.b,c.a);
                case SerializedPropertyType.ObjectReference:return new JValue(RegisterHandle(NativeReferenceId(p)));
                default:return JValue.CreateNull();
            }
        }
        static JObject Serialized(Object o)
        {
            var so=new SerializedObject(o); var p=so.GetIterator(); var fields=new JArray(); bool enter=true;
            while(fields.Count<150 && p.NextVisible(enter))
            {
                enter=false;
                fields.Add(Obj("path",p.propertyPath,"type",p.propertyType.ToString(),"value",ReadProp(p),"editable",p.editable,
                    "enum_options",p.propertyType==SerializedPropertyType.Enum?p.enumNames:null));
            }
            return Obj("id",ObjectHandle(o),"name",o.name,"type",o.GetType().FullName,"fields",fields);
        }
        static JArray ArrayN(JToken value,int n)
        {
            if(!(value is JArray a)||a.Count!=n) throw new Exception("Expected array of "+n+" numbers."); return a;
        }
        static void SetProperty(Object o,string path,JToken value)
        {
            if(!(o is Component) && !EditorUtility.IsPersistent(o)) throw new Exception("Expected a component or imported project asset.");
            if(o is Component && !EditorUtility.IsPersistent(o)) SceneComponent(ObjectHandle(o));
            if(EditorUtility.IsPersistent(o) && !AssetDatabase.GetAssetPath(o).StartsWith("Assets/")) throw new Exception("Only project Assets may be edited.");
            if(path=="m_Script"||path=="m_GameObject"||path.StartsWith("m_Prefab")||path.StartsWith("m_Corresponding")||path=="m_Father"||path.StartsWith("m_Children")||path=="m_RootOrder")
                throw new Exception("Internal structural fields must be modified with dedicated tools.");
            var so=new SerializedObject(o); var p=so.FindProperty(path);
            if(p==null || !p.editable || p.isArray) throw new Exception("Unknown or unsupported editable property.");
            switch(p.propertyType)
            {
                case SerializedPropertyType.Integer:p.longValue=(long)value; break;
                case SerializedPropertyType.Float:p.doubleValue=Number(value); break;
                case SerializedPropertyType.Boolean:p.boolValue=(bool)value; break;
                case SerializedPropertyType.String:p.stringValue=(string)value; break;
                case SerializedPropertyType.Enum:int index=(int)value; if(index<0||index>=p.enumNames.Length) throw new Exception("Enum index out of range."); p.enumValueIndex=index; break;
                case SerializedPropertyType.Vector2:var v2=ArrayN(value,2); p.vector2Value=new Vector2(Number(v2[0]),Number(v2[1])); break;
                case SerializedPropertyType.Vector3:p.vector3Value=Vector(value); break;
                case SerializedPropertyType.Vector4:var v4=ArrayN(value,4); p.vector4Value=new Vector4(Number(v4[0]),Number(v4[1]),Number(v4[2]),Number(v4[3])); break;
                case SerializedPropertyType.Color:var c=ArrayN(value,4); p.colorValue=new Color(Number(c[0]),Number(c[1]),Number(c[2]),Number(c[3])); break;
                case SerializedPropertyType.ObjectReference:int id=(int)value; p.objectReferenceValue=id==0?null:Find(id); break;
                default:throw new Exception("Unsupported serialized property type: "+p.propertyType);
            }
            Undo.RecordObject(o,"Unity Assistant: "+path); so.ApplyModifiedProperties(); Changed(o);
        }
        static JToken Dispatch(string tool,JObject a)
        {
            int id=Int(a,"id");
            switch(tool)
            {
                case "unity_status":
                    return Obj("bridge_version",Version,"unity_version",Application.unityVersion,"project",Root,"editing_enabled",AllowEdits,"confirm_edits",ConfirmEdits,
                        "play_mode",EditorApplication.isPlaying,"compiling",EditorApplication.isCompiling,"active_scene",SceneManager.GetActiveScene().path,
                        "scenes",new JArray(Enumerable.Range(0,SceneManager.sceneCount).Select(i=>SceneManager.GetSceneAt(i)).Select(s=>Obj("name",s.name,"path",s.path,"dirty",s.isDirty))));
                case "unity_hierarchy":
                    return Obj("objects",new JArray(AllObjects().Skip(Math.Max(0,Int(a,"offset"))).Take(Limit(a)).Select(Describe)));
                case "unity_inspect":
                    var inspected=SceneObject(id);
                    return Obj("object",Describe(inspected),"components",new JArray(inspected.GetComponents<Component>().Where(c=>c).Select(Serialized)));
                case "unity_assets":
                    var guids=AssetDatabase.FindAssets((string)a["query"]??"",new[]{"Assets"});
                    return Obj("total",guids.Length,"paths",new JArray(guids.Skip(Math.Max(0,Int(a,"offset"))).Take(Limit(a)).Select(AssetDatabase.GUIDToAssetPath)));
                case "unity_asset_inspect":
                    var asset=AssetDatabase.LoadMainAssetAtPath(AssetPath(a)); if(!asset) throw new Exception("Asset not found.");
                    var detail=Serialized(asset);
                    if(asset is Material am && am.shader)
                    {
                        detail["shader"]=am.shader.name;
                        var properties=new JArray();
                        for(int i=0;i<am.shader.GetPropertyCount();i++)
                        {
                            var pname=am.shader.GetPropertyName(i); var ptype=am.shader.GetPropertyType(i);
                            JToken v=JValue.CreateNull();
                            if(ptype==UnityEngine.Rendering.ShaderPropertyType.Color) { var color=am.GetColor(pname); v=new JArray(color.r,color.g,color.b,color.a); }
                            else if(ptype==UnityEngine.Rendering.ShaderPropertyType.Float || ptype==UnityEngine.Rendering.ShaderPropertyType.Range) v=new JValue(am.GetFloat(pname));
                            properties.Add(Obj("name",pname,"type",ptype.ToString(),"value",v));
                        }
                        detail["shader_properties"]=properties;
                    }
                    return detail;
                case "unity_console":return new JArray(logs.ToArray().Reverse().Take(Limit(a,50,250)));
                case "unity_create":
                case "unity_instantiate":
                    int parentId=Int(a,"parent_id"); if(parentId!=0) SceneObject(parentId);
                    Vector3? pos=a["position"]!=null?(Vector3?)Vector(a["position"]):null;
                    GameObject go;
                    if(tool=="unity_instantiate")
                    {
                        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(AssetPath(a));
                        if(!prefab) throw new Exception("Prefab or imported model not found.");
                        go=PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                        if(!go) throw new Exception("Could not instantiate asset.");
                    }
                    else
                    {
                        var kind=(string)a["primitive"]??"empty"; var name=Str(a,"name");
                        if(kind=="empty") go=new GameObject(name);
                        else if(kind=="UI") go=new GameObject(name,typeof(RectTransform));
                        else { if(!Enum.TryParse<PrimitiveType>(kind,out var primitive)||!Enum.IsDefined(typeof(PrimitiveType),primitive)) throw new Exception("Unknown primitive."); go=GameObject.CreatePrimitive(primitive); }
                        go.name=name;
                    }
                    Undo.IncrementCurrentGroup(); int group=Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Unity Assistant: create");
                    Undo.RegisterCreatedObjectUndo(go,"Unity Assistant: create");
                    if(parentId!=0) Parent(go,parentId);
                    if(pos.HasValue) { Undo.RecordObject(go.transform,"Unity Assistant: position"); go.transform.localPosition=pos.Value; }
                    Changed(go); Undo.CollapseUndoOperations(group); return Describe(go);
                case "unity_transform":
                    var g=SceneObject(id); var t=g.transform;
                    var position=a["position"]==null?t.localPosition:Vector(a["position"]);
                    var rotation=a["rotation"]==null?(Quaternion?)null:Quaternion.Euler(Vector(a["rotation"]));
                    var scale=a["scale"]==null?t.localScale:Vector(a["scale"]);
                    Undo.RecordObject(t,"Unity Assistant: transform"); t.localPosition=position; if(rotation.HasValue) t.localRotation=rotation.Value; t.localScale=scale; Changed(t); return Describe(g);
                case "unity_object":
                    var target=SceneObject(id); Undo.RecordObject(target,"Unity Assistant: object");
                    if(a["name"]!=null) target.name=Str(a,"name"); if(a["active"]!=null) target.SetActive((bool)a["active"]); Changed(target); return Describe(target);
                case "unity_reparent":
                    var child=SceneObject(id); var old=child.scene; Parent(child,Int(a,"parent_id")); Changed(child); EditorSceneManager.MarkSceneDirty(old); return Describe(child);
                case "unity_delete":
                    var doomed=SceneObject(id); var scene=doomed.scene; Undo.DestroyObjectImmediate(doomed); EditorSceneManager.MarkSceneDirty(scene); return Obj("deleted",id);
                case "unity_add_component":
                    var host=SceneObject(id); var typeName=Str(a,"type");
                    var types=TypeCache.GetTypesDerivedFrom<Component>().Where(ti=>ti.FullName==typeName&&!ti.IsAbstract&&!ti.ContainsGenericParameters&&ti!=typeof(Transform)).ToArray();
                    if(types.Length!=1) throw new Exception("Component type must be a unique, concrete fully qualified type.");
                    var added=Undo.AddComponent(host,types[0]); if(!added) throw new Exception("Could not add component."); Changed(host); return Serialized(added);
                case "unity_remove_component":
                    var component=SceneComponent(id); if(component is Transform) throw new Exception("Transform cannot be removed.");
                    var owner=component.gameObject; Undo.DestroyObjectImmediate(component); Changed(owner); return Obj("removed",id);
                case "unity_set_property":
                    var edit=Find(id); SetProperty(edit,Str(a,"property"),a["value"]??JValue.CreateNull()); return Serialized(edit);
                case "unity_material":
                    var mat=Find(id) as Material;
                    if(!mat || !EditorUtility.IsPersistent(mat) || !AssetDatabase.GetAssetPath(mat).StartsWith("Assets/")) throw new Exception("Expected a project material asset ID.");
                    var prop=Str(a,"property"); if(!mat.HasProperty(prop)) throw new Exception("Shader property not found.");
                    if((a["color"]==null)==(a["number"]==null)) throw new Exception("Specify exactly one of color or number.");
                    Undo.RecordObject(mat,"Unity Assistant: material");
                    if(a["color"]!=null) { var col=ArrayN(a["color"],4); mat.SetColor(prop,new Color(Number(col[0]),Number(col[1]),Number(col[2]),Number(col[3]))); }
                    else mat.SetFloat(prop,Number(a["number"]));
                    Changed(mat); return Obj("material",mat.name,"property",prop);
                case "unity_assign_material":
                    var renderer=SceneComponent(id) as Renderer; if(!renderer) throw new Exception("Renderer component ID required.");
                    var material=AssetDatabase.LoadAssetAtPath<Material>(AssetPath(a)); if(!material) throw new Exception("Material asset not found.");
                    var materials=renderer.sharedMaterials; int slot=Int(a,"slot"); if(slot<0||slot>=materials.Length) throw new Exception("Material slot out of range.");
                    Undo.RecordObject(renderer,"Unity Assistant: assign material"); materials[slot]=material; renderer.sharedMaterials=materials; Changed(renderer); return Obj("renderer",id,"slot",slot,"material",material.name);
                case "unity_create_material":
                    var materialPath=AssetPath(a); if(!materialPath.EndsWith(".mat",StringComparison.OrdinalIgnoreCase)) throw new Exception("Material path must end in .mat.");
                    var materialFile=AssetFull(materialPath);
                    if(File.Exists(materialFile)||File.Exists(materialFile+".meta")||!Directory.Exists(Path.GetDirectoryName(materialFile))) throw new Exception("Target must be a new .mat in an existing folder.");
                    var shader=Shader.Find(Str(a,"shader")); if(!shader) throw new Exception("Shader not found in this project.");
                    var newMaterial=new Material(shader);
                    try { AssetDatabase.CreateAsset(newMaterial,materialPath); }
                    catch { Object.DestroyImmediate(newMaterial); throw; }
                    return Obj("id",ObjectHandle(newMaterial),"path",materialPath,"shader",shader.name);
                case "unity_import_asset":
                    var source=Str(a,"source"); if(!Path.IsPathRooted(source)) throw new Exception("Use an explicit absolute path to the model or texture file.");
                    var destination=AssetPath(a); var dest=AssetFull(destination);
                    var extensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase){".fbx",".obj",".dae",".png",".jpg",".jpeg",".tga",".tif",".tiff",".exr",".hdr"};
                    string ext=Path.GetExtension(source);
                    if(!extensions.Contains(ext)||!string.Equals(ext,Path.GetExtension(destination),StringComparison.OrdinalIgnoreCase)) throw new Exception("Unsupported asset type or mismatched file extension.");
                    if(!File.Exists(source)||new FileInfo(source).Length>100L*1024*1024) throw new Exception("File missing or exceeds 100 MiB.");
                    if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0) throw new Exception("Source symlinks are not allowed.");
                    if(File.Exists(dest)||File.Exists(dest+".meta")||!Directory.Exists(Path.GetDirectoryName(dest))) throw new Exception("Target must be new and in an existing folder.");
                    File.Copy(source,dest,false); AssetDatabase.ImportAsset(destination);
                    var imported=AssetDatabase.LoadMainAssetAtPath(destination);
                    return Obj("path",destination,"id",ObjectHandle(imported),"imported",imported!=null);
                case "unity_read_script":
                    var rp=AssetPath(a); var f=ScriptFull(rp);
                    if(!File.Exists(f)||new FileInfo(f).Length>1024*1024) throw new Exception("Script missing or exceeds 1 MiB.");
                    var bytes=File.ReadAllBytes(f); return Obj("path",rp,"sha256",Hash(bytes),"content",new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF'));
                case "unity_write_script":
                    var wp=AssetPath(a); var wf=ScriptFull(wp); var expected=Str(a,"expected_sha256"); var content=(string)a["content"];
                    if(content==null) throw new Exception("Content required.");
                    var data=new UTF8Encoding(false).GetBytes(content); if(data.Length>1024*1024) throw new Exception("Script exceeds 1 MiB.");
                    if(!Directory.Exists(Path.GetDirectoryName(wf))) throw new Exception("Target folder must already exist.");
                    bool exists=File.Exists(wf);
                    if(exists)
                    {
                        if(new FileInfo(wf).Length>1024*1024) throw new Exception("Existing file too large.");
                        var previous=File.ReadAllBytes(wf); if(Hash(previous)!=expected) throw new Exception("File changed; read it again before writing.");
                        var backup=Path.Combine(BridgeDir,"backups",Guid.NewGuid().ToString("N"),wp.Replace('/',Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(backup)); File.WriteAllBytes(backup,previous);
                        var temp=wf+"."+Guid.NewGuid().ToString("N")+".tmp";
                        File.WriteAllBytes(temp,data);
                        try { File.Replace(temp,wf,null); } finally { if(File.Exists(temp)) File.Delete(temp); }
                    }
                    else
                    {
                        if(expected!="new") throw new Exception("For a new script use expected_sha256 'new'.");
                        using(var file=new FileStream(wf,FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(data,0,data.Length);
                    }
                    EditorApplication.delayCall+=()=>AssetDatabase.Refresh();
                    return Obj("path",wp,"sha256",Hash(data),"backup_created",exists,"note","Unity may recompile and stop the bridge. Restart it after compilation.");
                case "unity_save_scene":
                    var active=SceneManager.GetActiveScene(); if(string.IsNullOrEmpty(active.path)) throw new Exception("Save this unnamed scene in Unity first.");
                    if(!EditorSceneManager.SaveScene(active)) throw new Exception("Scene save failed."); AssetDatabase.SaveAssets(); return Obj("saved",active.path);
                case "unity_open_scene":
                    if(Enumerable.Range(0,SceneManager.sceneCount).Select(i=>SceneManager.GetSceneAt(i)).Any(s=>s.isDirty)) throw new Exception("Unsaved scenes exist. Save or discard in Unity first.");
                    var path=AssetPath(a); if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) throw new Exception("Scene not found.");
                    return Obj("opened",EditorSceneManager.OpenScene(path,OpenSceneMode.Single).path);
                case "unity_play":
                    EditorApplication.isPlaying=(bool)a["enabled"]; return Obj("requested_play_mode",(bool)a["enabled"]);
                case "unity_undo": Undo.PerformUndo(); return Obj("undo_requested",true);
                case "unity_select": var selected=SceneObject(id); Selection.activeGameObject=selected; SceneView.lastActiveSceneView?.FrameSelected(); return Obj("selected",id);
                case "unity_screenshot":
                    Camera camera=id==0?Camera.main:Find(id) as Camera;
                    if(!camera && id!=0 && Find(id) is GameObject cameraGo) camera=cameraGo.GetComponent<Camera>();
                    if(!camera) throw new Exception("No camera found. Supply a camera component or GameObject ID.");
                    int width=Mathf.Clamp(Int(a,"width",960),64,1280),height=Mathf.Clamp(Int(a,"height",540),64,720);
                    var rt=RenderTexture.GetTemporary(width,height,24); var saved=camera.targetTexture; var prior=RenderTexture.active; Texture2D texture=null;
                    try
                    {
                        camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt; texture=new Texture2D(width,height,TextureFormat.RGB24,false);
                        texture.ReadPixels(new Rect(0,0,width,height),0,0); texture.Apply();
                        return Obj("png",Convert.ToBase64String(texture.EncodeToPNG()),"width",width,"height",height);
                    }
                    finally { camera.targetTexture=saved; RenderTexture.active=prior; if(texture) Object.DestroyImmediate(texture); RenderTexture.ReleaseTemporary(rt); }
                default:throw new Exception("Tool unavailable.");
            }
        }
    }

    internal sealed class StudioWindow : EditorWindow
    {
        [MenuItem("Window/Unity Studio Assistant")]
        static void Open() => GetWindow<StudioWindow>("Studio Assistant");
        void OnGUI()
        {
            EditorGUILayout.LabelField("Unity Studio Assistant " + StudioBridge.Version,EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Local MCP bridge • Unity 6\nOnly clients on this computer with the project connection token can connect.", MessageType.Info);
            using(new EditorGUI.DisabledScope(StudioBridge.Running))
                StudioBridge.Port=EditorGUILayout.IntField("Local port",StudioBridge.Port);
            EditorGUILayout.LabelField("Status",StudioBridge.Running?"Running on 127.0.0.1":"Stopped");
            if(StudioBridge.Running) { if(GUILayout.Button("Stop bridge")) StudioBridge.Stop(); }
            else { if(GUILayout.Button("Start bridge")) StudioBridge.Start(); }
            using(new EditorGUI.DisabledScope(!StudioBridge.Running))
            {
                StudioBridge.AllowEdits=EditorGUILayout.Toggle("Enable editing",StudioBridge.AllowEdits);
                StudioBridge.ConfirmEdits=EditorGUILayout.Toggle("Confirm every edit",StudioBridge.ConfirmEdits);
            }
            EditorGUILayout.HelpBox("Deletion, script writes, asset imports/creation, scene opening/saving and Undo always need your confirmation. Scene editing is blocked during Play Mode. Script changes are backed up, not Undoable. Editing resets when the bridge stops.",MessageType.Warning);
            if(GUILayout.Button("Use this project as default")) {
                try { StudioBridge.DefaultProject(); EditorUtility.DisplayDialog("Default project","Local MCP clients can now discover this project.","OK"); }
                catch(Exception e) { EditorUtility.DisplayDialog("Could not set default",e.Message,"OK"); }
            }
            if(!string.IsNullOrEmpty(StudioBridge.LastError)) EditorGUILayout.HelpBox(StudioBridge.LastError,MessageType.Error);
            EditorGUILayout.LabelField("Install the MCP adapter separately from the ZIP.",EditorStyles.wordWrappedLabel);
        }
        void OnInspectorUpdate()=>Repaint();
    }
}
