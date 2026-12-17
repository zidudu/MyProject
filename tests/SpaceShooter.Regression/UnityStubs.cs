// Test-only Unity surface. Executes game C# state logic, NOT Unity physics, rendering,
// serialization, native object lifecycle, or real animation. Never copy into Assets.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    public class SerializeField : Attribute { }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string text) { } }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }
    public class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RequireComponent : Attribute
    {
        public RequireComponent(Type a) { }
        public RequireComponent(Type a, Type b) { }
        public RequireComponent(Type a, Type b, Type c) { }
    }
    public class Object
    {
        public string name;
        internal bool destroyed;
        public static implicit operator bool(Object o) => !ReferenceEquals(o, null) && !o.destroyed;
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed;
            bool bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object o) => ReferenceEquals(this, o);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object o, float delay = 0)
        {
            if (o == null) return;
            if (delay > 0) { TestRuntime.Pending.Add((Time.time + delay, () => Destroy(o))); return; }
            if (o is GameObject go)
            {
                go.SetActive(false);
                foreach (var c in go.components.ToArray()) { TestRuntime.Call(c, "OnDestroy"); c.destroyed = true; }
            }
            else if (o is Component c) { TestRuntime.Call(c, "OnDisable"); TestRuntime.Call(c, "OnDestroy"); }
            o.destroyed = true;
        }
        public static T Instantiate<T>(T original, Vector3 pos, Quaternion rot) where T : Object
        {
            TestRuntime.InstantiateCount++;
            return new GameObject(original?.name ?? "clone") { transform = { position = pos, rotation = rot } } as T;
        }
        public static T Instantiate<T>(T original, Vector3 pos, Quaternion rot, Transform parent) where T : Object
        { T result = Instantiate(original, pos, rot); if (result is GameObject go) go.transform.parent = parent; return result; }
        public static T Instantiate<T>(T original) where T : Object => Instantiate(original, Vector3.zero, Quaternion.identity);
        public static T FindObjectOfType<T>() where T : Component => GameObject.All.Where(g => g.activeInHierarchy).Select(g => g.GetComponent<T>()).FirstOrDefault(c => c != null);
        public static T[] FindObjectsOfType<T>() where T : Component => GameObject.All.Where(g => g.activeInHierarchy).Select(g => g.GetComponent<T>()).Where(c => c != null).ToArray();
    }
    public class GameObject : Object
    {
        internal static readonly List<GameObject> All = new List<GameObject>();
        internal readonly List<Component> components = new List<Component>();
        public Transform transform;
        public string tag = "Untagged";
        public int layer;
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf && !destroyed;
        public GameObject(string name = "test") { this.name = name; transform = new Transform { gameObject = this }; components.Add(transform); All.Add(this); }
        public T AddComponent<T>() where T : Component, new() { var c = new T { gameObject = this }; components.Add(c); return c; }
        public T GetComponent<T>() where T : class => components.OfType<T>().FirstOrDefault();
        public T GetComponentInChildren<T>() where T : class => GetComponent<T>() ?? transform.children.Select(c => c.gameObject.GetComponentInChildren<T>()).FirstOrDefault(c => c != null);
        public T GetComponentInParent<T>() where T : class => GetComponent<T>() ?? transform.parent?.gameObject.GetComponentInParent<T>();
        public T[] GetComponentsInChildren<T>() where T : class => components.OfType<T>().Concat(transform.children.SelectMany(c => c.gameObject.GetComponentsInChildren<T>())).ToArray();
        public void SetActive(bool value)
        {
            if (activeSelf == value) return;
            activeSelf = value;
            foreach (var c in components.ToArray())
            {
                TestRuntime.Call(c, value ? "OnEnable" : "OnDisable");
                if (!value && c is MonoBehaviour mb) mb.StopAllCoroutines();
            }
        }
        public bool CompareTag(string value) => tag == value;
        public static GameObject Find(string name) => All.FirstOrDefault(g => g && g.activeSelf && g.name == name);
        public static GameObject FindWithTag(string tag) => All.FirstOrDefault(g => g && g.activeSelf && g.tag == tag);
        public static GameObject FindGameObjectWithTag(string tag) => FindWithTag(tag);
        public static GameObject[] FindGameObjectsWithTag(string tag) => All.Where(g => g && g.activeSelf && g.tag == tag).ToArray();
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();
        public T GetComponentInChildren<T>() where T : class => gameObject.GetComponentInChildren<T>();
        public T GetComponentInParent<T>() where T : class => gameObject.GetComponentInParent<T>();
        public T[] GetComponentsInChildren<T>() where T : class => gameObject.GetComponentsInChildren<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class => GetComponentsInChildren<T>();
        public bool TryGetComponent<T>(out T value) where T : class { value = GetComponent<T>(); return value != null; }
        public bool CompareTag(string tag) => gameObject.CompareTag(tag);
    }
    public class Behaviour : Component { public bool enabled = true; public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy; }
    public class Coroutine { internal IEnumerator routine; internal float due; internal MonoBehaviour owner; internal bool cancelled; }
    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator r)
        {
            var c = new Coroutine { routine = r, owner = this };
            TestRuntime.Routines.Add(c); TestRuntime.Step(c); return c;
        }
        public void StopCoroutine(Coroutine c) { if (c != null) c.cancelled = true; }
        public void StopAllCoroutines() { foreach (var c in TestRuntime.Routines.Where(c => c.owner == this)) c.cancelled = true; }
        public void InvokeRepeating(string method, float delay, float interval) { }
        public void CancelInvoke(string method) { }
        public void CancelInvoke() { }
    }
    public static class TestRuntime
    {
        internal static readonly List<Coroutine> Routines = new List<Coroutine>();
        internal static readonly List<(float due, Action run)> Pending = new List<(float, Action)>();
        public static int InstantiateCount;
        public static void Reset()
        {
            Routines.Clear(); Pending.Clear(); GameObject.All.Clear(); InstantiateCount = 0;
            Time.time = 0; Time.deltaTime = 0.02f; Input.Clear(); Physics.Hits = Array.Empty<Collider>();
            Physics.RaycastResults.Clear(); Debug.Errors.Clear(); SceneManagement.SceneManager.LoadCount = 0;
        }
        public static object Call(object target, string method, params object[] args)
        {
            var m = target.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            try { return m?.Invoke(target, args); } catch (TargetInvocationException e) { throw e.InnerException; }
        }
        internal static void Step(Coroutine c)
        {
            if (c.cancelled) return;
            if (!c.routine.MoveNext()) { c.cancelled = true; return; }
            c.due = Time.time + (c.routine.Current is WaitForSeconds wait ? wait.seconds : 0.00001f);
        }
        public static void Advance(float duration)
        {
            int steps = (int)Math.Ceiling(duration / 0.02f);
            for (int i = 0; i < steps; i++)
            {
                Time.deltaTime = 0.02f; Time.time += Time.deltaTime;
                foreach (var c in Routines.ToArray()) if (!c.cancelled && c.owner && c.owner.gameObject.activeInHierarchy && c.due <= Time.time) Step(c);
                foreach (var p in Pending.ToArray()) if (p.due <= Time.time) { Pending.Remove(p); p.run(); }
            }
        }
    }
    public class Transform : Component, IEnumerable
    {
        public Vector3 position, localPosition, localScale = Vector3.one;
        public Quaternion rotation = Quaternion.identity, localRotation = Quaternion.identity;
        public Transform parent;
        public List<Transform> children = new List<Transform>();
        public Vector3 forward => Vector3.forward; public Vector3 right => Vector3.right; public Vector3 up => Vector3.up;
        public Vector3 eulerAngles => rotation.eulerAngles;
        public void Translate(Vector3 value) { position += value; }
        public void Rotate(Vector3 value) { }
        public Vector3 TransformDirection(Vector3 value) => value;
        public void LookAt(Vector3 point) { }
        public void SetPositionAndRotation(Vector3 pos, Quaternion rot) { position = pos; rotation = rot; }
        public bool IsChildOf(Transform root) => this == root || (parent != null && parent.IsChildOf(root));
        public IEnumerator GetEnumerator() => children.GetEnumerator();
    }
    public struct Vector2
    {
        public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator *(Vector2 a, float b) => new Vector2(a.x * b, a.y * b);
    }
    public struct Vector3
    {
        public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float this[int index] { get => index == 0 ? x : index == 1 ? y : z; set { if(index==0)x=value; else if(index==1)y=value; else z=value; } }
        public static Vector3 zero => new Vector3(); public static Vector3 one => new Vector3(1, 1, 1);
        public static Vector3 up => new Vector3(0, 1, 0); public static Vector3 down => new Vector3(0, -1, 0);
        public static Vector3 forward => new Vector3(0, 0, 1); public static Vector3 right => new Vector3(1, 0, 0);
        public float sqrMagnitude => x * x + y * y + z * z; public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this / magnitude : zero;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => a + -b;
        public static Vector3 operator -(Vector3 a) => a * -1;
        public static Vector3 operator *(Vector3 a, float b) => new Vector3(a.x * b, a.y * b, a.z * b);
        public static Vector3 operator *(float b, Vector3 a) => a * b;
        public static Vector3 operator /(Vector3 a, float b) => a * (1 / b);
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.000001f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object o) => o is Vector3 v && this == v;
        public override int GetHashCode() => HashCode.Combine(x, y, z);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 ClampMagnitude(Vector3 a, float max) => a.magnitude > max ? a.normalized * max : a;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public static Vector3 SmoothDamp(Vector3 a, Vector3 b, ref Vector3 v, float time) => b;
    }
    public struct Quaternion
    {
        public Vector3 eulerAngles;
        public static Quaternion identity => new Quaternion();
        public static Quaternion Euler(float x, float y, float z) => new Quaternion { eulerAngles = new Vector3(x, y, z) };
        public static Quaternion LookRotation(Vector3 direction) => identity;
    }
    public static class Mathf
    {
        public static float Clamp(float v, float a, float b) => Math.Min(b, Math.Max(a, v));
        public static int Clamp(int v, int a, int b) => Math.Min(b, Math.Max(a, v));
        public static float Clamp01(float v) => Clamp(v, 0, 1);
        public static float Max(float a, float b) => Math.Max(a, b); public static int Max(int a, int b) => Math.Max(a,b);
        public static float Min(float a, float b) => Math.Min(a, b); public static int Min(int a, int b) => Math.Min(a,b);
        public static float Abs(float a) => Math.Abs(a); public static bool Approximately(float a, float b) => Math.Abs(a-b)<0.00001f;
    }
    public static class Time { public static float time, deltaTime = 0.02f, fixedDeltaTime = 0.02f, timeScale = 1; }
    public class WaitForSeconds { public float seconds; public WaitForSeconds(float seconds) { this.seconds = seconds; } }
    public enum KeyCode { Tab, Space, R, T, V, LeftShift, LeftControl }
    public static class Input
    {
        public static readonly HashSet<KeyCode> Held = new HashSet<KeyCode>(), Down = new HashSet<KeyCode>();
        public static readonly HashSet<int> MouseDown = new HashSet<int>();
        public static readonly Dictionary<string,float> Axes = new Dictionary<string,float>();
        // 실제 Unity처럼 스무딩된 GetAxis와 즉시값 GetAxisRaw를 따로 지정할 수 있습니다.
        public static readonly Dictionary<string,float> RawAxes = new Dictionary<string,float>();
        public static bool GetKey(KeyCode k) => Held.Contains(k); public static bool GetKeyDown(KeyCode k) => Down.Contains(k);
        public static bool GetKeyUp(KeyCode k) => false; public static bool GetMouseButtonDown(int b) => MouseDown.Contains(b);
        public static bool GetMouseButton(int b) => MouseDown.Contains(b);
        public static float GetAxis(string name) => Axes.TryGetValue(name, out float f) ? f : 0;
        public static float GetAxisRaw(string name) => RawAxes.TryGetValue(name, out float f) ? f : GetAxis(name);
        public static void Clear() { Held.Clear(); Down.Clear(); MouseDown.Clear(); Axes.Clear(); RawAxes.Clear(); }
    }
    public static class Random { public static int Range(int min, int max) => min; public static float Range(float min, float max) => min; }
    [Flags] public enum RigidbodyConstraints { None=0, FreezeRotationX=1, FreezeRotationY=2, FreezeRotationZ=4, FreezeRotation=7 }
    public enum ForceMode { Force, Impulse }
    public enum RigidbodyInterpolation { None, Interpolate, Extrapolate }
    public class Rigidbody : Component
    {
        public float mass; public bool isKinematic, useGravity; public Vector3 velocity, angularVelocity;
        public RigidbodyConstraints constraints; public int ForceCalls, ExplosionCalls;
        public RigidbodyInterpolation interpolation;
        public Vector3 position { get => transform.position; set => transform.position = value; }
        public Quaternion rotation { get => transform.rotation; set => transform.rotation = value; }
        public void AddForce(Vector3 f, ForceMode mode = ForceMode.Force) { ForceCalls++; velocity += f; }
        public void AddExplosionForce(float f, Vector3 pos, float radius, float upwards = 0) { ExplosionCalls++; }
        public void MovePosition(Vector3 p) { position = p; } public void MoveRotation(Quaternion q) { rotation = q; }
    }
    public struct Bounds { public Vector3 extents; }
    public class Collider : Behaviour
    {
        public bool isTrigger; public Bounds bounds;
        public Rigidbody attachedRigidbody => GetComponentInParent<Rigidbody>();
    }
    public class CapsuleCollider : Collider { public Vector3 center; public float height = 2, radius = 0.5f; public int direction = 1; }
    public struct ContactPoint { public Vector3 point, normal; }
    public class Collision
    {
        public Collider collider; public GameObject gameObject => collider.gameObject; public Transform transform => collider.transform;
        public Rigidbody rigidbody => collider.attachedRigidbody;
        public ContactPoint[] contacts = Array.Empty<ContactPoint>(); public int contactCount => contacts.Length;
        public ContactPoint GetContact(int index) => contacts[index];
    }
    public struct LayerMask
    {
        public int value; public static implicit operator int(LayerMask m) => m.value; public static implicit operator LayerMask(int v) => new LayerMask { value=v };
        public static int GetMask(params string[] names) => names.Aggregate(0, (m,n) => m | (1 << NameToLayer(n)));
        public static int NameToLayer(string name) => name == "MONSTER_BODY" ? 6 : name == "BARREL" ? 3 : name == "Player" ? 8 : 0;
    }
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }
    public struct RaycastHit { public Collider collider; public Transform transform => collider.transform; public Vector3 point, normal; public float distance; }
    public static class Physics
    {
        public const int DefaultRaycastLayers = ~(1<<2); public static Collider[] Hits = Array.Empty<Collider>();
        public static readonly Queue<RaycastHit?> RaycastResults = new Queue<RaycastHit?>();
        public static RaycastHit[] Blockers = Array.Empty<RaycastHit>();
        public static RaycastHit[] RaycastAll(Vector3 p, Vector3 d, float max, int mask, QueryTriggerInteraction q) => Blockers;
        public static Collider[] OverlapSphere(Vector3 pos, float radius, int mask, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) => Hits;
        public static bool Raycast(Vector3 p, Vector3 d, out RaycastHit hit, float max, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal)
        { var r = RaycastResults.Count > 0 ? RaycastResults.Dequeue() : null; hit = r ?? default; return r.HasValue; }
    }
    public class Texture : Object { }
    public class Material { public Texture mainTexture; public Vector2 mainTextureOffset; }
    public class MeshRenderer : Behaviour { public Material material = new Material(); }
    public class AudioClip : Object { }
    public class AudioSource : Behaviour { public void PlayOneShot(AudioClip c, float volume = 1) { } }
    public class AnimationState { public string name; public float speed = 1; public float normalizedTime, time; }
    public class Animation : Behaviour, IEnumerable
    {
        public readonly List<AnimationState> states = new List<AnimationState>(); public string lastClip;
        public AnimationState this[string key] => states.FirstOrDefault(s => s.name == key);
        public void CrossFade(string name, float duration = 0.3f) { lastClip=name; }
        public void Play(string name) { lastClip = name; }
        public bool IsPlaying(string name) => lastClip == name;
        public IEnumerator GetEnumerator() => states.GetEnumerator();
    }
    public class Animator : Behaviour
    {
        public float speed = 1; public readonly Dictionary<int,bool> bools = new Dictionary<int,bool>();
        public static int StringToHash(string text) => text.GetHashCode();
        public void SetBool(int id, bool value) { bools[id] = value; }
        public void SetFloat(int id, float value) { } public void SetTrigger(int id) { } public void ResetTrigger(int id) { }
    }
    public static class Resources { public static T Load<T>(string path) where T : Object => null; }
    public struct Color { public static Color green, blue, red; }
    public static class Gizmos { public static Color color; public static void DrawWireSphere(Vector3 pos, float radius) { } }
    public static class Debug
    {
        public static readonly List<string> Errors = new List<string>();
        public static void Log(object text) { } public static void LogWarning(object text) { }
        public static void LogError(object text) { Errors.Add(text.ToString()); }
        public static void DrawRay(Vector3 p, Vector3 d, Color c) { }
    }
    public static class Application { public static void Quit() { } }
}
namespace UnityEngine.UI
{
    public class Image : UnityEngine.Behaviour { public float fillAmount; }
    public class Slider : UnityEngine.Behaviour { public float value; }
}
namespace TMPro { public class TMP_Text : UnityEngine.Behaviour { public string text; } }
namespace UnityEngine.AI
{
    public class NavMeshAgent : UnityEngine.Behaviour
    {
        public float speed = 3, angularSpeed = 120, acceleration = 8;
        public bool isOnNavMesh = true, pathPending, updatePosition=true, updateRotation=true;
        public UnityEngine.Vector3 nextPosition; private UnityEngine.Vector3 target; private bool stopped;
        private void Check() { if (!enabled || !isOnNavMesh) throw new InvalidOperationException("Inactive NavMeshAgent access"); }
        public bool isStopped { get => stopped; set { Check(); stopped=value; } }
        public UnityEngine.Vector3 destination { get => target; set { Check(); target=value; } }
        public bool SetDestination(UnityEngine.Vector3 pos) { destination=pos; return true; }
        public void ResetPath() { Check(); }
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { public int buildIndex; }
    public static class SceneManager
    {
        public static int LoadCount; public static Scene GetActiveScene() => new Scene { buildIndex=1 };
        public static void LoadScene(int index) { LoadCount++; } public static void LoadScene(string name) { LoadCount++; }
    }
}
namespace Unity.VisualScripting { }
namespace Unity.Mathematics { }
