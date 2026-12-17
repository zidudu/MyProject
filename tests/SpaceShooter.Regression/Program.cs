using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using TMPro;
using UObject = UnityEngine.Object;

internal static class Program
{
    private static readonly List<(string name, Action run)> Cases = new List<(string, Action)>();
    private static void Case(string name, Action run) => Cases.Add((name, run));
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Near(float actual, float expected, string message) => Check(Math.Abs(actual - expected) < 0.001f, $"{message}: {actual} != {expected}");
    private static object Call(object target, string method, params object[] args) => TestRuntime.Call(target, method, args);
    private static T Component<T>(string name) where T : Component, new() => new GameObject(name).AddComponent<T>();
    private static void Reset()
    {
        TestRuntime.Reset(); Physics.Blockers = Array.Empty<RaycastHit>();
        typeof(PlayerCtrl).GetField("OnPlayerDie", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, null);
        GameManager.instance = null; GameManager.totScore = 0;
    }
    private static GameManager Manager()
    {
        var m = Component<GameManager>("manager");
        m.gameOverUI = new GameObject("gameOver"); m.aimingUI = new GameObject("aim");
        m.ammoText = Component<TMP_Text>("ammo"); m.scoreText = Component<TMP_Text>("score");
        m.LastscoreText = Component<TMP_Text>("lastScore"); m.reloadButtonUI = new GameObject("reloadButton");
        m.reloadProgressImage = Component<Image>("reloadProgress"); m.reloadText = Component<TMP_Text>("reloadText");
        m.slowMotionOverlay = Component<Image>("slow"); m.tButtonFill = Component<Image>("cooldown");
        Call(m, "Awake"); Call(m, "OnEnable"); Call(m, "Start"); return m;
    }
    private static PlayerCtrl Player()
    {
        var go = new GameObject("player") { tag = "PLAYER", layer = 8 };
        go.AddComponent<Rigidbody>(); go.AddComponent<CapsuleCollider>();
        var animation = go.AddComponent<Animation>();
        foreach (string name in new[] { "Idle Rifle", "Walk_Rifle", "Run_Rifle", "Reloading", "Fire_SniperRifle", "Jump_Rifle", "Death_Rifle" })
            animation.states.Add(new AnimationState { name = name, speed = 1.25f });
        var p = go.AddComponent<PlayerCtrl>(); Call(p, "Awake"); Call(p, "Start"); return p;
    }
    private static MonsterCtrl Monster()
    {
        var go = new GameObject("monster") { tag = "MONSTER", layer = 6 };
        go.AddComponent<Rigidbody>(); go.AddComponent<NavMeshAgent>(); go.AddComponent<Animator>(); go.AddComponent<Collider>();
        var m = go.AddComponent<MonsterCtrl>(); m.hpSlider = Component<Slider>("monsterHP");
        Call(m, "Awake"); Call(m, "OnEnable"); return m;
    }
    private static Collider ChildCollider(GameObject parent, string tag = "Untagged")
    {
        var go = new GameObject("child") { tag = tag, layer = parent.layer };
        go.transform.parent = parent.transform; parent.transform.children.Add(go.transform); return go.AddComponent<Collider>();
    }
    private static Collision Contact(Collider collider, Vector3 normal) => new Collision { collider = collider, contacts = new[] { new ContactPoint { normal = normal } } };
    private static FirePos Gun(PlayerCtrl p)
    {
        var go = new GameObject("gun"); go.transform.parent = p.transform; go.AddComponent<AudioSource>();
        var g = go.AddComponent<FirePos>(); g.bullet = new GameObject("bullet prefab");
        g.firePos = go.transform; Call(g, "Start"); return g;
    }
    private static void Fire(FirePos g, Collider target = null)
    {
        Input.Held.Add(KeyCode.Tab); Input.MouseDown.Add(0);
        if (target != null) Physics.RaycastResults.Enqueue(new RaycastHit { collider = target, point = Vector3.zero, normal = Vector3.up, distance = 10 });
        Call(g, "LateUpdate"); Input.Clear();
    }

    public static int Main()
    {
        Case("partial reload accepts once, blocks firing, and refills exactly once", () => {
            var m=Manager(); Check(m.TryShootBullet(), "initial fire"); Check(m.CurrentAmmo==29,"ammo consumed");
            Check(m.TryStartReload(),"partial reload"); Check(!m.TryStartReload(),"duplicate rejected");
            Check(!m.TryShootBullet(),"cannot fire during reload"); TestRuntime.Advance(2.1f);
            Check(!m.IsReloading && m.CurrentAmmo==30,"refilled"); Check(m.TryShootBullet(),"fire during completion UI");
            TestRuntime.Advance(1.2f); Check(m.CurrentAmmo==29,"no delayed refill");
        });
        Case("empty reload repeated requests cannot queue extra refills", () => {
            var m=Manager(); for(int i=0;i<30;i++)m.TryShootBullet();
            Check(m.TryStartReload(),"empty reload");
            for(int i=0;i<6;i++){TestRuntime.Advance(.2f);Check(!m.TryStartReload(),"R spam rejected");}
            TestRuntime.Advance(1f); m.TryShootBullet(); TestRuntime.Advance(3f); Check(m.CurrentAmmo==29,"no ammo exploit");
        });
        Case("game over cancels reload and freezes score and firing", () => {
            var m=Manager(); m.TryShootBullet(); m.TryStartReload(); m.DisplayScore(10); m.IsGameOver=true;
            TestRuntime.Advance(4); Check(m.CurrentAmmo==29 && !m.IsReloading,"cancelled refill");
            Check(!m.TryShootBullet()&&!m.TryStartReload(),"actions stopped");m.DisplayScore(10);Check(GameManager.totScore==10,"score frozen");
        });
        Case("two bullets award ten points, corpse hits and explosions award none", () => {
            Manager(); var monster=Monster(); monster.OnDamage(Vector3.zero,Vector3.up); Check(!monster.IsDead,"first hit survives");
            monster.OnDamage(Vector3.zero,Vector3.up); Check(monster.IsDead && GameManager.totScore==10,"single kill");
            monster.OnDamage(Vector3.zero,Vector3.up);monster.ForceDie();monster.ApplyExplosion(Vector3.zero,10);
            Check(GameManager.totScore==10,"idempotent kill");
        });
        Case("HP zero dies once and cannot heal after death", () => {
            var m=Manager();var p=Player();int deaths=0;PlayerCtrl.OnPlayerDie+=()=>{deaths++;Check(p.IsDead&&m.IsGameOver,"state committed before notification");};
            var punch=Component<Collider>("punch");punch.gameObject.tag="PUNCH";
            for(int i=0;i<10;i++)Call(p,"OnTriggerEnter",punch);
            Check(p.IsDead&&p.currHp==0&&deaths==1,"dies on tenth hit");Call(p,"OnTriggerEnter",punch);
            var item=Component<Collider>("health");item.gameObject.tag="HEALTH";Call(p,"OnTriggerEnter",item);
            Check(p.currHp==0&&deaths==1,"no corpse damage/heal");
        });
        Case("retired manager unsubscribes before next scene death", () => {
            var old=Manager();UObject.Destroy(old.gameObject);Check(GameManager.instance==null,"singleton cleared");
            var current=Manager();var p=Player();p.currHp=0;Call(p,"Update");
            Check(current.IsGameOver&&!old.IsGameOver,"only current manager notified");
        });
        Case("restart handlers and new scene manager reset score", () => {
            var m=Manager();m.DisplayScore(70);m.RestartCurrentScene();
            Check(UnityEngine.SceneManagement.SceneManager.LoadCount==1,"manager restart loads scene");
            UObject.Destroy(m.gameObject);var current=Manager();Check(GameManager.totScore==0,"new round score");
            current.DisplayScore(20);var restart=Component<RestartManager>("restart");restart.RestartCurrentScene();
            UObject.Destroy(current.gameObject);Manager();Check(GameManager.totScore==0,"legacy restart score");
        });
        Case("dead player cannot instantiate bullets or spend ammunition", () => {
            var m=Manager();var p=Player();var gun=Gun(p);p.currHp=0;Call(p,"Update");
            int count=TestRuntime.InstantiateCount;Fire(gun);Check(m.CurrentAmmo==30&&count==TestRuntime.InstantiateCount,"death firing blocked");
        });
        Case("same-frame reload wins before gun LateUpdate", () => {
            var m=Manager();var p=Player();var gun=Gun(p);m.TryShootBullet();
            Input.Down.Add(KeyCode.R);Input.Held.Add(KeyCode.Tab);Input.MouseDown.Add(0);
            Call(p,"Update");int count=TestRuntime.InstantiateCount;Call(gun,"LateUpdate");
            Check(m.IsReloading&&m.CurrentAmmo==29&&count==TestRuntime.InstantiateCount,"reload priority");
        });
        Case("wall blocks hitscan damage but still spends a shot", () => {
            var m=Manager();var p=Player();var gun=Gun(p);var target=Monster();var wall=Component<Collider>("wall");
            Physics.Blockers=new[]{new RaycastHit{collider=wall,distance=5}};
            Fire(gun,target.GetComponent<Collider>());Fire(gun,target.GetComponent<Collider>());
            Check(!target.IsDead&&m.CurrentAmmo==28,"wall stops damage");
            Physics.Blockers=Array.Empty<RaycastHit>();Fire(gun,target.GetComponent<Collider>());Fire(gun,target.GetComponent<Collider>());
            Check(target.IsDead&&GameManager.totScore==10,"clear path damages");
        });
        Case("child collider hit resolves its parent monster", () => {
            Manager();var p=Player();var gun=Gun(p);var target=Monster();var child=ChildCollider(target.gameObject);
            Fire(gun,child);Fire(gun,child);Check(target.IsDead,"child hit damage");
        });
        Case("ground required for jumping and wall contact cannot enable it", () => {
            Manager();var p=Player();var body=p.GetComponent<Rigidbody>();var wall=Component<Collider>("wall");
            Call(p,"OnCollisionEnter",Contact(wall,Vector3.right));Input.Down.Add(KeyCode.Space);Call(p,"Update");Call(p,"FixedUpdate");
            Check(body.ForceCalls==0,"wall is not ground");
            var floor=Component<Collider>("floor");Call(p,"OnCollisionEnter",Contact(floor,Vector3.up));Call(p,"Update");Call(p,"FixedUpdate");
            Check(body.ForceCalls==1,"one ground jump");Call(p,"Update");Call(p,"FixedUpdate");Check(body.ForceCalls==1,"no airborne repeat");
        });
        Case("slide-to-dash restores original collider and uses configured speed", () => {
            Manager();var p=Player();var capsule=p.GetComponent<CapsuleCollider>();float height=capsule.height;
            Call(p,"OnCollisionEnter",Contact(Component<Collider>("floor"),Vector3.up));
            Input.Axes["Vertical"]=1;Input.Held.Add(KeyCode.LeftControl);Call(p,"Update");Call(p,"FixedUpdate");
            Check(capsule.height<height,"sliding capsule");Near(p.GetComponent<Rigidbody>().velocity.z,p.runSpeed+p.SlidingSpeed,"slide speed");
            Input.Held.Add(KeyCode.LeftShift);Call(p,"Update");Call(p,"FixedUpdate");Near(capsule.height,height,"restored capsule");
        });
        Case("slow duration and cooldown agree with UI and restore departed targets", () => {
            var m=Manager();var p=Player();var monster=Monster();var agent=monster.GetComponent<NavMeshAgent>();float original=agent.speed;
            Physics.Hits=new[]{monster.GetComponent<Collider>(),ChildCollider(monster.gameObject)};
            Check(m.TryActivateTimeManipulation(5,10),"activate");Call(p,"Update");Near(agent.speed,original*.5f,"slow once");
            Near(monster.GetComponent<Animator>().speed,.5f,"compound collider dedup");
            Physics.Hits=Array.Empty<Collider>();TestRuntime.Advance(5.1f);Call(m,"Update");Call(p,"Update");
            Check(!m.IsTimeManipulationActive&&m.IsTimeCooldownActive&&!m.slowMotionOverlay.gameObject.activeSelf,"five second effect");
            Near(agent.speed,original,"departed target restored");Near(p.GetComponent<Animation>().states[0].speed,1.25f,"original clip speed restored");
            Check(!m.TryActivateTimeManipulation(5,10),"cooldown blocks");TestRuntime.Advance(10.1f);Call(m,"Update");
            Check(!m.IsTimeCooldownActive&&!m.tButtonFill.gameObject.activeSelf,"cooldown ends");
        });
        Case("death restores active slow effects", () => {
            var m=Manager();var p=Player();var target=Monster();Physics.Hits=new[]{target.GetComponent<Collider>()};
            m.TryActivateTimeManipulation(5,10);Call(p,"Update");p.currHp=0;Call(p,"Update");
            Near(target.GetComponent<NavMeshAgent>().speed,3,"death restores target");Check(!m.IsTimeManipulationActive,"death clears timer");
        });
        Case("speed multiplier never compounds", () => {
            var m=Monster();var a=m.GetComponent<Animator>();m.SetSpeedMultiplier(.5f);m.SetSpeedMultiplier(.5f);Near(a.speed,.5f,"reapply");
            m.SetSpeedMultiplier(1);Near(a.speed,1,"restore baseline");
        });
        Case("barrel explosion deduplicates compound colliders and outlives source", () => {
            Manager();var target=Monster();var barrel=Component<BarrelCtrl>("barrel");barrel.gameObject.AddComponent<Rigidbody>();Call(barrel,"Start");
            Physics.Hits=new[]{target.GetComponent<Collider>(),ChildCollider(target.gameObject)};
            var one=Component<Collider>("bullet1");one.gameObject.tag="BULLET";var two=Component<Collider>("bullet2");two.gameObject.tag="BULLET";
            Call(barrel,"OnCollisionEnter",Contact(one,Vector3.up));Call(barrel,"OnCollisionEnter",Contact(one,Vector3.up));
            Check(target.GetComponent<Rigidbody>().ExplosionCalls==0,"one bullet cannot count twice");
            Call(barrel,"OnCollisionEnter",Contact(two,Vector3.up));Call(barrel,"OnCollisionEnter",Contact(two,Vector3.up));
            Check(target.GetComponent<Rigidbody>().ExplosionCalls==1,"one explosion per monster");
            UObject.Destroy(barrel.gameObject);Call(target,"FixedUpdate");TestRuntime.Advance(2.1f);
            Check(target.IsDead&&GameManager.totScore==10,"independent death timer and inactive agent safety");
        });
        Case("shooting an exploding monster cannot double award", () => {
            Manager();var target=Monster();target.ApplyExplosion(Vector3.zero,10);target.OnDamage(Vector3.zero,Vector3.up);target.OnDamage(Vector3.zero,Vector3.up);
            TestRuntime.Advance(2.1f);Check(GameManager.totScore==10,"cancelled explosion death duplicate");
        });
        Case("dead or launched monster hand cannot damage player", () => {
            Manager();var p=Player();var dead=Monster();var hand=ChildCollider(dead.gameObject,"PUNCH");dead.ForceDie();
            Call(p,"OnTriggerEnter",hand);Near(p.currHp,100,"dead hand blocked");
            var launched=Monster();var hand2=ChildCollider(launched.gameObject,"PUNCH");launched.ApplyExplosion(Vector3.zero,10);
            Call(p,"OnTriggerEnter",hand2);Near(p.currHp,100,"launched hand blocked");
            var live=Monster();live.state=MonsterCtrl.State.ATTACK;Call(p,"OnTriggerEnter",ChildCollider(live.gameObject,"PUNCH"));Near(p.currHp,90,"live attack allowed");
        });
        Case("spawn cap and no-point cases are safe", () => {
            var m=Manager();m.monster=new GameObject("prefab");m.maxMonsters=2;
            Call(m,"CreateMonster");Check(TestRuntime.InstantiateCount==0,"no points");
            m.points.Add(new GameObject("spawn").transform);for(int i=0;i<5;i++)Call(m,"CreateMonster");
            Check(TestRuntime.InstantiateCount==2,"spawn cap");m.IsGameOver=true;Call(m,"CreateMonster");Check(TestRuntime.InstantiateCount==2,"gameover spawn");
        });
        Case("missing optional scene UI and camera references do not throw", () => {
            var m=Component<GameManager>("bareManager");Call(m,"Awake");Call(m,"OnEnable");Call(m,"Start");Call(m,"Update");
            m.TryShootBullet();m.TryStartReload();TestRuntime.Advance(3.2f);m.IsGameOver=true;
            var camera=Component<FollowCam>("camera");Call(camera,"LateUpdate");
        });
        Case("reload and death prevent aiming UI", () => {
            var m=Manager();m.TryShootBullet();m.TryStartReload();Input.Held.Add(KeyCode.Tab);Call(m,"Update");
            Check(!m.aimingUI.activeSelf,"reload hides aim");m.IsGameOver=true;Call(m,"Update");Check(!m.aimingUI.activeSelf,"death hides aim");
        });
        Case("disabled player restores exact slow targets", () => {
            var m=Manager();var p=Player();var target=Monster();Physics.Hits=new[]{target.GetComponent<Collider>()};
            m.TryActivateTimeManipulation(5,10);Call(p,"Update");p.gameObject.SetActive(false);
            Near(target.GetComponent<NavMeshAgent>().speed,3,"disable restores target");
            Near(p.GetComponent<Animation>().states[0].speed,1.25f,"disable restores animation");
        });
        Case("serialized scene duration overrides drive both effect and UI", () => {
            var m=Manager();var p=Player();p.slowDuration=10;p.slowCooldown=5;
            Input.Down.Add(KeyCode.T);Call(p,"Update");Input.Clear();TestRuntime.Advance(5.1f);Call(m,"Update");
            Check(m.IsTimeManipulationActive&&m.slowMotionOverlay.gameObject.activeSelf,"scene remains active past 5s");
            TestRuntime.Advance(5.1f);Call(m,"Update");Check(!m.IsTimeManipulationActive&&m.IsTimeCooldownActive,"scene cooldown");
            TestRuntime.Advance(5.1f);Check(!m.IsTimeCooldownActive,"five second scene cooldown");
        });
        Case("navigation and explosion physics have one movement owner", () => {
            Manager();var go=new GameObject("physics monster");var body=go.AddComponent<Rigidbody>();body.mass=30;body.useGravity=false;
            var nav=go.AddComponent<NavMeshAgent>();go.AddComponent<Animator>();var monster=go.AddComponent<MonsterCtrl>();
            Call(monster,"Awake");Call(monster,"OnEnable");Check(body.isKinematic&&nav.enabled,"navigation owns movement");Near(body.mass,30,"preserve configured mass");
            monster.ApplyExplosion(Vector3.zero,10);Check(!body.isKinematic&&!nav.enabled,"explosion owns movement");
            monster.InitializeMonster();Check(body.isKinematic&&nav.enabled,"reinitialize navigation");Near(body.mass,30,"restore configured mass");
            TestRuntime.Advance(2.1f);Check(!monster.IsDead,"cancel old explosion timer");
        });
        Case("movement uses raw input for instant full speed", () => {
            Manager();var p=Player();Call(p,"OnCollisionEnter",Contact(Component<Collider>("floor"),Vector3.up));
            Input.Axes["Vertical"]=.2f;Input.RawAxes["Vertical"]=1;Call(p,"Update");Call(p,"FixedUpdate");
            Near(p.GetComponent<Rigidbody>().velocity.z,p.moveSpeed,"first frame reaches walk speed");
        });
        Case("mouse spike is ignored for the first frames only", () => {
            Manager();var p=Player();Input.Axes["Mouse X"]=50;
            for(int i=0;i<3;i++){Call(p,"Update");Near(p.r,0,"warmup frame "+i+" ignores mouse");}
            Call(p,"Update");Near(p.r,50,"mouse works after warmup");
        });
        Case("player rigidbody interpolates without overriding scene choice", () => {
            var p=Player();Check(p.GetComponent<Rigidbody>().interpolation==RigidbodyInterpolation.Interpolate,"interpolation enabled");
            Reset();var go=new GameObject("player2"){tag="PLAYER",layer=8};var body=go.AddComponent<Rigidbody>();
            body.interpolation=RigidbodyInterpolation.Extrapolate;go.AddComponent<CapsuleCollider>();go.AddComponent<Animation>();
            Call(go.AddComponent<PlayerCtrl>(),"Awake");Check(body.interpolation==RigidbodyInterpolation.Extrapolate,"scene setting kept");
        });
        int failed=0;
        foreach(var test in Cases)
        {
            Reset();try{test.run();Console.WriteLine("PASS "+test.name);}catch(Exception e){failed++;Console.WriteLine("FAIL "+test.name+": "+e);}
        }
        Console.WriteLine($"RESULT: {Cases.Count-failed}/{Cases.Count} passed (test doubles; Unity native integration not executed)");
        return failed==0?0:1;
    }
}
