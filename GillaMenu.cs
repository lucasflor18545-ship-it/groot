using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.XR;

[assembly: MelonInfo(typeof(GillaMenu.Main), "Gilla Menu", "1.0.0", "groot")]
[assembly: MelonGame(null, null)]

namespace GillaMenu
{
    public class Main : MelonMod
    {
        public static Main I;
        public static Menu Menu;
        public static Features F;
        Vector3 lastH;

        public override void OnInitializeMelon()
        {
            I = this;
            R.Init();
            F = new Features();
            MelonLogger.Msg("GillaMenu geladen - X links oeffnet das Menue");
        }

        public override void OnUpdate()
        {
            if (Menu == null)
            {
                if (Camera.main == null) return;
                Menu = new Menu();
                Menu.Build();
                return;
            }
            InputX.Tick();
            if (InputX.XPressed) Menu.Toggle();
            try { F.Tick(); } catch (Exception e) { MelonLogger.Error(e.ToString()); }
            Menu.Tick();
        }

        public override void OnFixedUpdate()
        {
            if (F == null || !F.speed) { lastH = Vector3.zero; return; }
            var root = Rigs.Local;
            if (root == null) return;
            var rb = root.GetComponent<Rigidbody>();
            if (rb == null) return;
            var v = rb.velocity;
            var h = new Vector3(v.x, 0f, v.z);
            var add = h - lastH;
            if (add.sqrMagnitude > 0.0004f && h.magnitude < F.maxSpeed)
                rb.velocity = new Vector3(v.x + add.x * (F.speedMult - 1f), v.y, v.z + add.z * (F.speedMult - 1f));
            lastH = new Vector3(rb.velocity.x, 0f, rb.velocity.z);
        }
    }

    public static class InputX
    {
        static InputDevice L, R;
        static bool _x, _y, _st;
        public static bool XPressed, YPressed, StickClick, GripR;
        public static Vector2 LStick;

        public static void Tick()
        {
            if (!L.isValid) L = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!R.isValid) R = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            bool x = false, y = false, st = false; float g = 0f;
            L.TryGetFeatureValue(CommonUsages.primaryButton, out x);
            L.TryGetFeatureValue(CommonUsages.secondaryButton, out y);
            L.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out st);
            R.TryGetFeatureValue(CommonUsages.grip, out g);

            XPressed = x && !_x;
            YPressed = y && !_y;
            StickClick = st && !_st;
            GripR = g > 0.6f;
            _x = x; _y = y; _st = st;

            L.TryGetFeatureValue(CommonUsages.primary2DAxis, out LStick);
        }
    }

    public static class Haptic
    {
        public static void Pulse(float amp = 0.4f, float dur = 0.03f)
        {
            var d = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            HapticCapabilities cap;
            if (d.TryGetHapticCapabilities(out cap) && cap.supportsImpulse) d.SendHapticImpulse(0, amp, dur);
        }
    }

    public static class R
    {
        public static Assembly Asm;
        public static readonly BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static readonly string[] SpeedFields = { "swingForce", "moveSpeed", "speed", "swingPower" };
        public static readonly string[] BoltFields = { "bolt", "ammo", "arrows", "darts", "charges" };
        public static readonly string[] VipFields = { "isVip", "hasVip", "vip", "vipOwner", "ownsVip" };
        public static readonly string[] RoleFields = { "isMonster", "isShapeshifter", "shapeshifter", "monster", "role", "transformed", "isTransformed", "infected" };
        public static readonly string[] OreNames = { "gold", "diamond", "ore", "crystal", "gem", "coin", "scrap" };
        public static readonly string[] SpawnMethods = { "SpawnOre", "SpawnItem", "RPC_SpawnOre", "RPC_SpawnItem", "SpawnPickup", "Spawn" };
        public static readonly string[] AdminMethods = { "SetMonster", "RPC_SetMonster", "ForceMonster", "RPC_ForceMonster", "AssignMonster" };
        public static readonly string[] PlayerTypeHints = { "Player", "Rig", "Ape", "Gorilla", "Gilla" };

        public static void Init()
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var n = a.GetName().Name;
                if (n == "Assembly-CSharp" || n.StartsWith("Gilla")) { Asm = a; break; }
            }
        }

        public static bool NameHas(string name, string[] parts)
        {
            foreach (var p in parts)
                if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static Type Photon()
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] ts;
                try { ts = a.GetTypes(); } catch { continue; }
                foreach (var t in ts) if (t.Name == "PhotonNetwork") return t;
            }
            return null;
        }

        public static Type FindTypeName(string full)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { var t = a.GetType(full); if (t != null) return t; } catch { }
            }
            return null;
        }
    }

    public class Menu
    {
        class Entry { public Func<string> Text; public Action Act; }

        public bool Open;
        GameObject root;
        TextMesh title, pageTxt;
        readonly List<TextMesh> labels = new List<TextMesh>();
        readonly List<MeshRenderer> bgs = new List<MeshRenderer>();
        readonly List<Entry> entries = new List<Entry>();
        int cat, cursor, scroll;
        float repeat, scale = 1f;

        static readonly string[] Cats = { "MOVEMENT", "ESP", "SPAWN", "PLAYER", "ADMIN", "SETTINGS" };
        const int VIS = 7;
        const float STEP = 0.08f;

        public void Build()
        {
            root = new GameObject("GillaMenuRoot");
            root.SetActive(false);

            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(panel.GetComponent<Collider>());
            panel.transform.SetParent(root.transform, false);
            panel.transform.localScale = new Vector3(0.105f, 0.16f, 1f);
            panel.GetComponent<MeshRenderer>().material = Mat(new Color(0.05f, 0.06f, 0.08f, 0.94f));

            var edge = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(edge.GetComponent<Collider>());
            edge.transform.SetParent(panel.transform, false);
            edge.transform.localScale = new Vector3(1.05f, 1.03f, 1f);
            edge.transform.localPosition = new Vector3(0, 0, 0.001f);
            edge.GetComponent<MeshRenderer>().material = Mat(new Color(0.55f, 0.75f, 1f));

            title = Label(panel.transform, "", new Vector3(0, 0.40f, -0.001f), 0.20f, new Color(0.75f, 0.88f, 1f));
            pageTxt = Label(panel.transform, "", new Vector3(0, 0.325f, -0.001f), 0.14f, new Color(0.6f, 0.72f, 0.88f));

            for (int i = 0; i < VIS; i++)
            {
                var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
                UnityEngine.Object.Destroy(bg.GetComponent<Collider>());
                bg.transform.SetParent(panel.transform, false);
                bg.transform.localPosition = new Vector3(0, 0.235f - i * STEP, -0.001f);
                bg.transform.localScale = new Vector3(0.92f, 0.072f, 1f);
                var mr = bg.GetComponent<MeshRenderer>();
                mr.material = Mat(new Color(0.15f, 0.19f, 0.27f, 0.96f));
                bgs.Add(mr);
                labels.Add(Label(bg.transform, "", new Vector3(0, 0, -0.001f), 0.13f, Color.white));
            }
            Refresh();
        }

        Material Mat(Color c)
        {
            var sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            if (m.HasProperty("unity_GUIZTestMode")) m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = 3900;
            m.color = c;
            return m;
        }

        TextMesh Label(Transform p, string s, Vector3 lp, float sz, Color c)
        {
            var go = new GameObject("lbl");
            go.transform.SetParent(p, false);
            go.transform.localPosition = lp;
            go.transform.localScale = Vector3.one * sz;
            var tm = go.AddComponent<TextMesh>();
            tm.text = s;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = c;
            tm.characterSize = 0.1f;
            tm.fontSize = 50;
            return tm;
        }

        public void Toggle()
        {
            Open = !Open;
            root.SetActive(Open);
            Haptic.Pulse(0.5f, 0.04f);
        }

        void BuildEntries()
        {
            entries.Clear();
            var f = Main.F;
            switch (cat)
            {
                case 0:
                    entries.Add(E(() => T(f.speed) + "Speed Hack", () => f.speed = !f.speed));
                    entries.Add(E(() => "Speed Mult: x" + f.speedMult.ToString("0.0"), () => f.speedMult = f.speedMult >= 6f ? 1.5f : f.speedMult + 1f));
                    entries.Add(E(() => T(f.fly) + "Fly (Grip halten)", () => f.fly = !f.fly));
                    entries.Add(E(() => T(f.fastFly) + "Fast Fly", () => f.fastFly = !f.fastFly));
                    entries.Add(E(() => "Fly Speed: " + f.flySpeed.ToString("0.0"), () => f.flySpeed = f.flySpeed >= 20f ? 4f : f.flySpeed + 2f));
                    entries.Add(E(() => T(f.noclip) + "Noclip", () => f.noclip = !f.noclip));
                    entries.Add(E(() => T(f.lowGrav) + "Low Gravity", () => { f.lowGrav = !f.lowGrav; if (f.lowGrav) f.highGrav = false; }));
                    entries.Add(E(() => T(f.highGrav) + "High Gravity", () => { f.highGrav = !f.highGrav; if (f.highGrav) f.lowGrav = false; }));
                    break;
                case 1:
                    entries.Add(E(() => T(f.esp) + "ESP Master", () => f.esp = !f.esp));
                    entries.Add(E(() => T(f.espPlayers) + "Spieler (blau)", () => f.espPlayers = !f.espPlayers));
                    entries.Add(E(() => T(f.espShapes) + "Shapeshifter (rot)", () => f.espShapes = !f.espShapes));
                    entries.Add(E(() => T(f.espMonster) + "Monster (rot)", () => f.espMonster = !f.espMonster));
                    entries.Add(E(() => T(f.espOres) + "Ores", () => f.espOres = !f.espOres));
                    entries.Add(E(() => "ESP Dist: " + f.espDist.ToString("0"), () => f.espDist = f.espDist >= 150f ? 20f : f.espDist + 10f));
                    break;
                case 2:
                    entries.Add(E(() => "Ore Typ: " + Spawner.CurrentName(), () => Spawner.CycleOre()));
                    entries.Add(E(() => "Spawn x1", () => Spawner.Queue(1)));
                    entries.Add(E(() => "Spawn x10", () => Spawner.Queue(10)));
                    entries.Add(E(() => "Spawn x50", () => Spawner.Queue(50)));
                    entries.Add(E(() => "Spawn x100", () => Spawner.Queue(100)));
                    entries.Add(E(() => "Spawn Dist: " + Spawner.Dist.ToString("0.0"), () => Spawner.Dist = Spawner.Dist >= 3f ? 0.8f : Spawner.Dist + 0.4f));
                    break;
                case 3:
                    entries.Add(E(() => T(f.bolts) + "Infinity Bolts", () => f.bolts = !f.bolts));
                    entries.Add(E(() => T(f.longArms) + "Long Arms", () => f.longArms = !f.longArms));
                    entries.Add(E(() => T(f.nametags) + "Nametags", () => f.nametags = !f.nametags));
                    break;
                case 4:
                    entries.Add(E(() => T(VipAdmin.Spoof) + "VIP Spoof", () => VipAdmin.Toggle()));
                    entries.Add(E(() => "-- Spieler --", null));
                    var list = Rigs.All();
                    if (list.Count == 0) entries.Add(E(() => "keine gefunden", null));
                    foreach (var rig in list)
                    {
                        string nm = Rigs.NameOf(rig);
                        entries.Add(E(() => "Monster -> " + nm, () => VipAdmin.ForceMonster(nm)));
                    }
                    break;
                case 5:
                    entries.Add(E(() => "Config speichern", () => Config.Save()));
                    entries.Add(E(() => "Config laden", () => Config.Load()));
                    entries.Add(E(() => "Alles aus", () => f.DisableAll()));
                    entries.Add(E(() => "Menue Scale: " + scale.ToString("0.0"), () => scale = scale >= 2f ? 0.6f : scale + 0.2f));
                    break;
            }
            if (cursor >= entries.Count) cursor = Math.Max(0, entries.Count - 1);
            scroll = Mathf.Clamp(scroll, 0, Math.Max(0, entries.Count - VIS));
            UpdateLabels();
        }

        Entry E(Func<string> text, Action act) { return new Entry { Text = text, Act = act }; }
        string T(bool b) { return b ? "[x] " : "[ ] "; }

        void UpdateLabels()
        {
            title.text = Cats[cat];
            pageTxt.text = "< " + (cat + 1) + "/" + Cats.Length + " >   " + (entries.Count == 0 ? 0 : scroll + 1) + "-" + Math.Min(entries.Count, scroll + VIS) + "/" + entries.Count;
            for (int i = 0; i < VIS; i++)
            {
                int idx = scroll + i;
                bool has = idx < entries.Count;
                labels[i].text = has ? entries[idx].Text() : "";
                bgs[i].material.color = has && idx == cursor
                    ? new Color(0.35f, 0.55f, 0.85f, 0.96f)
                    : new Color(0.15f, 0.19f, 0.27f, 0.96f);
            }
        }

        void Refresh() { BuildEntries(); }

        public void Tick()
        {
            if (!Open || root == null) return;
            var l = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            Vector3 pos; Quaternion rot;
            if (l.TryGetFeatureValue(CommonUsages.devicePosition, out pos) &&
                l.TryGetFeatureValue(CommonUsages.deviceRotation, out rot))
                root.transform.SetPositionAndRotation(pos + rot * new Vector3(0f, 0.03f, 0.11f), rot * Quaternion.Euler(-20f, 0f, 0f));
            root.transform.localScale = Vector3.one * scale;

            var s = InputX.LStick;
            repeat -= Time.deltaTime;
            if (repeat <= 0f)
            {
                if (Mathf.Abs(s.y) > 0.55f)
                {
                    cursor = Mathf.Clamp(cursor + (s.y > 0 ? -1 : 1), 0, entries.Count - 1);
                    repeat = 0.14f;
                    Refresh();
                }
                else if (Mathf.Abs(s.x) > 0.55f)
                {
                    cat = (cat + (s.x > 0 ? 1 : Cats.Length - 1)) % Cats.Length;
                    cursor = 0; scroll = 0;
                    repeat = 0.3f;
                    Refresh();
                }
            }
            if (cursor < scroll) scroll = cursor;
            if (cursor >= scroll + VIS) scroll = cursor - VIS + 1;

            if (InputX.StickClick && cursor < entries.Count && entries[cursor].Act != null)
            {
                entries[cursor].Act();
                Haptic.Pulse(0.6f, 0.04f);
                Refresh();
            }
        }
    }

    public class Features
    {
        public bool speed, fly, fastFly, noclip, lowGrav, highGrav, esp, espPlayers, espShapes, espMonster, espOres, bolts, longArms, nametags;
        public float speedMult = 2.5f, flySpeed = 6f, maxSpeed = 40f, espDist = 40f;

        readonly List<KeyValuePair<FieldInfo, object>> speedSaved = new List<KeyValuePair<FieldInfo, object>>();
        bool speedApplied;

        public void DisableAll()
        {
            speed = fly = fastFly = noclip = lowGrav = highGrav = esp = espPlayers = espShapes = espMonster = espOres = bolts = longArms = nametags = false;
            Esp.Clear();
        }

        public void Tick()
        {
            var root = Rigs.Local;
            if (root == null) { Rigs.Refresh(); return; }

            Physics.gravity = lowGrav ? new Vector3(0, -2.5f, 0)
                            : highGrav ? new Vector3(0, -30f, 0)
                            : new Vector3(0, -9.81f, 0);

            var head = Camera.main != null ? Camera.main.transform : root;
            var rb = root.GetComponent<Rigidbody>();
            if (rb != null) rb.useGravity = !(fly || noclip);

            if (fly || noclip)
            {
                float sp = flySpeed * (fastFly ? 2.5f : 1f) * Time.deltaTime;
                if (noclip || InputX.GripR)
                {
                    if (rb != null) rb.velocity = Vector3.zero;
                    root.position += head.forward * sp;
                }
            }

            ApplySpeedField();
            Bolts.Tick(bolts);
            Esp.Tick(this);
            Nametags.Tick(nametags);
            Spawner.Tick();
        }

        void ApplySpeedField()
        {
            if (speed && !speedApplied)
            {
                speedApplied = true;
                var root = Rigs.Local; if (root == null) return;
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    foreach (var fi in mb.GetType().GetFields(R.All))
                    {
                        if (fi.FieldType != typeof(float)) continue;
                        if (!R.NameHas(fi.Name, R.SpeedFields)) continue;
                        try { speedSaved.Add(new KeyValuePair<FieldInfo, object>(fi, mb)); fi.SetValue(mb, (float)fi.GetValue(mb) * speedMult); }
                        catch { }
                    }
                }
            }
            else if (!speed && speedApplied)
            {
                speedApplied = false;
                foreach (var kv in speedSaved) { try { kv.Key.SetValue(kv.Value, (float)kv.Key.GetValue(kv.Value) / speedMult); } catch { } }
                speedSaved.Clear();
            }
        }
    }

    public static class Rigs
    {
        static readonly List<Transform> list = new List<Transform>();
        static float next;
        public static Transform Local;

        public static Transform LocalRoot()
        {
            if (Camera.main == null) return null;
            var t = Camera.main.transform;
            while (t.parent != null) t = t.parent;
            return t;
        }

        public static void Refresh()
        {
            next = Time.time + 1f;
            Local = LocalRoot();
            list.Clear();
            if (Local == null) return;
            foreach (var c in Resources.FindObjectsOfTypeAll<Component>())
            {
                if (c == null) continue;
                if (!R.NameHas(c.GetType().Name, R.PlayerTypeHints)) continue;
                var t = c.transform;
                while (t.parent != null) t = t.parent;
                if (t == Local || list.Contains(t)) continue;
                if (t.GetComponentInChildren<Renderer>() == null) continue;
                list.Add(t);
            }
        }

        public static List<Transform> All()
        {
            if (Time.time > next) Refresh();
            return list;
        }

        public static string NameOf(Transform t)
        {
            var pv = t.GetComponent("PhotonView");
            if (pv != null)
            {
                var owner = pv.GetType().GetProperty("Owner")?.GetValue(pv);
                if (owner != null)
                {
                    var nick = owner.GetType().GetProperty("NickName")?.GetValue(owner) as string;
                    if (!string.IsNullOrEmpty(nick)) return nick;
                }
            }
            return t.name;
        }
    }

    public static class Role
    {
        public enum Kind { Normal, Shapeshifter, Monster }
        static readonly Dictionary<Transform, Kind> cache = new Dictionary<Transform, Kind>();

        public static void Reset() { cache.Clear(); }

        public static Kind Of(Transform t)
        {
            Kind k;
            if (cache.TryGetValue(t, out k)) return k;
            k = Detect(t);
            cache[t] = k;
            return k;
        }

        static Kind Detect(Transform t)
        {
            foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                foreach (var fi in mb.GetType().GetFields(R.All))
                {
                    if (!R.NameHas(fi.Name, R.RoleFields)) continue;
                    object v;
                    try { v = fi.GetValue(mb); } catch { continue; }
                    if (v is bool b && b)
                        return fi.Name.ToLower().Contains("shape") ? Kind.Shapeshifter : Kind.Monster;
                    if (v is Enum)
                    {
                        var s = v.ToString().ToLower();
                        if (s.Contains("shape")) return Kind.Shapeshifter;
                        if (s.Contains("monster")) return Kind.Monster;
                    }
                    if (v is string str)
                    {
                        var s = str.ToLower();
                        if (s.Contains("shape")) return Kind.Shapeshifter;
                        if (s.Contains("monster")) return Kind.Monster;
                    }
                }
            }
            var n = t.name.ToLower();
            if (n.Contains("shape")) return Kind.Shapeshifter;
            if (n.Contains("monster")) return Kind.Monster;
            return Kind.Normal;
        }
    }

    public static class Nametags
    {
        public static void Tick(bool on)
        {
            foreach (var t in Rigs.All())
            {
                var tag = t.Find("_tag");
                if (!on) { if (tag != null) UnityEngine.Object.Destroy(tag.gameObject); continue; }
                if (tag != null) continue;
                var go = new GameObject("_tag");
                go.transform.SetParent(t, false);
                go.transform.localPosition = new Vector3(0, 1.6f, 0);
                var tm = go.AddComponent<TextMesh>();
                tm.text = Rigs.NameOf(t);
                tm.anchor = TextAnchor.MiddleCenter;
                tm.characterSize = 0.1f;
                tm.color = Color.cyan;
            }
        }
    }

    public static class Esp
    {
        static readonly Dictionary<Transform, LineRenderer> lines = new Dictionary<Transform, LineRenderer>();
        static readonly Vector3[] C =
        {
            new Vector3(-1,0,-1), new Vector3(1,0,-1), new Vector3(1,0,1), new Vector3(-1,0,1),
            new Vector3(-1,1,-1), new Vector3(1,1,-1), new Vector3(1,1,1), new Vector3(-1,1,1)
        };
        static readonly int[] E = { 0,1, 1,2, 2,3, 3,0, 4,5, 5,6, 6,7, 7,4, 0,4, 1,5, 2,6, 3,7 };
        static readonly Color Red = new Color(1f, 0.15f, 0.15f);
        static readonly Color Blue = new Color(0.25f, 0.55f, 1f);
        static float roleNext;

        static Material Mat()
        {
            var sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            if (m.HasProperty("unity_GUIZTestMode")) m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            if (m.HasProperty("_ZTest")) m.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.renderQueue = 4000;
            return m;
        }

        public static void Clear()
        {
            foreach (var lr in lines.Values) if (lr != null) UnityEngine.Object.Destroy(lr.gameObject);
            lines.Clear();
        }

        public static void Tick(Features f)
        {
            if (!f.esp) { if (lines.Count > 0) Clear(); return; }
            if (Time.time > roleNext) { Role.Reset(); roleNext = Time.time + 0.4f; }

            var cam = Camera.main;
            if (cam == null) return;
            var rigs = Rigs.All();

            var stale = new List<Transform>();
            foreach (var k in lines.Keys) if (k == null || !rigs.Contains(k)) stale.Add(k);
            foreach (var k in stale) { if (lines[k] != null) UnityEngine.Object.Destroy(lines[k].gameObject); lines.Remove(k); }

            foreach (var rig in rigs)
            {
                if (Vector3.Distance(rig.position, cam.transform.position) > f.espDist) continue;
                var kind = Role.Of(rig);
                bool show = kind == Role.Kind.Normal ? f.espPlayers : kind == Role.Kind.Shapeshifter ? f.espShapes : f.espMonster;

                LineRenderer lr;
                if (!lines.TryGetValue(rig, out lr) || lr == null)
                {
                    var go = new GameObject("_esp");
                    go.transform.SetParent(rig, false);
                    lr = go.AddComponent<LineRenderer>();
                    lr.useWorldSpace = false;
                    lr.material = Mat();
                    lr.widthMultiplier = 0.02f;
                    lr.positionCount = E.Length;
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lr.receiveShadows = false;
                    for (int i = 0; i < E.Length; i++)
                        lr.SetPosition(i, new Vector3(C[E[i]].x * 0.55f, C[E[i]].y * 1.5f + 0.15f, C[E[i]].z * 0.55f));
                    lines[rig] = lr;
                }
                lr.gameObject.SetActive(show);
                var col = kind == Role.Kind.Normal ? Blue : Red;
                lr.startColor = col;
                lr.endColor = col;
                if (lr.material != null) lr.material.color = col;
            }
        }
    }

    public static class Spawner
    {
        public static float Dist = 1.2f;
        static int oreIdx;
        static readonly Queue<int> queue = new Queue<int>();
        static GameObject prefab;
        static readonly List<KeyValuePair<MethodInfo, object>> spawners = new List<KeyValuePair<MethodInfo, object>>();
        static float nextScan;

        public static string CurrentName() { return R.OreNames[oreIdx]; }
        public static void CycleOre() { oreIdx = (oreIdx + 1) % R.OreNames.Length; prefab = null; }
        public static void Queue(int n) { for (int i = 0; i < n; i++) queue.Enqueue(i); }

        public static void Tick()
        {
            for (int i = 0; i < 8 && queue.Count > 0; i++) SpawnOne(queue.Dequeue());
        }

        static void Scan()
        {
            nextScan = Time.time + 5f;
            spawners.Clear();
            foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (mb == null) continue;
                foreach (var m in mb.GetType().GetMethods(R.All))
                {
                    if (!R.NameHas(m.Name, R.SpawnMethods)) continue;
                    var p = m.GetParameters();
                    if (p.Length < 1 || p.Length > 2) continue;
                    if (p[0].ParameterType != typeof(Vector3)) continue;
                    spawners.Add(new KeyValuePair<MethodInfo, object>(m, mb));
                }
            }
        }

        static void SpawnOne(int i)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var t = cam.transform;
            float ang = i * 0.7f;
            float rad = 0.12f + i * 0.012f;
            Vector3 pos = t.position + t.forward * Dist
                        + t.right * Mathf.Cos(ang) * rad
                        + t.up * (Mathf.Sin(ang) * rad - 0.4f);

            if (Time.time > nextScan) Scan();
            foreach (var kv in spawners)
            {
                try
                {
                    if (kv.Key.GetParameters().Length == 1) kv.Key.Invoke(kv.Value, new object[] { pos });
                    else kv.Key.Invoke(kv.Value, new object[] { pos, Quaternion.identity });
                    return;
                }
                catch { }
            }
            if (TryPhoton(pos)) return;
            TryLocal(pos);
        }

        static bool TryPhoton(Vector3 pos)
        {
            var pn = R.Photon();
            if (pn == null) return false;
            var name = PrefabName();
            if (name == null) return false;
            try
            {
                var m = pn.GetMethod("Instantiate", new[] { typeof(string), typeof(Vector3), typeof(Quaternion), typeof(byte) });
                if (m == null) return false;
                m.Invoke(null, new object[] { name, pos, Quaternion.identity, (byte)0 });
                return true;
            }
            catch { return false; }
        }

        static string PrefabName()
        {
            if (prefab != null) return prefab.name;
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go == null) continue;
                if (!R.NameHas(go.name, R.OreNames)) continue;
                prefab = go;
                return go.name;
            }
            return null;
        }

        static void TryLocal(Vector3 pos)
        {
            if (prefab == null) return;
            var go = UnityEngine.Object.Instantiate(prefab, pos, Quaternion.identity);
            go.SetActive(true);
        }
    }

    public static class Bolts
    {
        static readonly List<KeyValuePair<FieldInfo, object>> fields = new List<KeyValuePair<FieldInfo, object>>();
        static float next;

        public static void Tick(bool on)
        {
            if (!on) return;
            if (Time.time > next)
            {
                next = Time.time + 4f;
                fields.Clear();
                foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
                {
                    if (mb == null) continue;
                    foreach (var fi in mb.GetType().GetFields(R.All))
                    {
                        if (fi.FieldType != typeof(int) && fi.FieldType != typeof(float)) continue;
                        if (!R.NameHas(fi.Name, R.BoltFields)) continue;
                        fields.Add(new KeyValuePair<FieldInfo, object>(fi, mb));
                    }
                }
            }
            foreach (var kv in fields)
            {
                try
                {
                    if (kv.Key.FieldType == typeof(int))
                    {
                        if ((int)kv.Key.GetValue(kv.Value) < 900) kv.Key.SetValue(kv.Value, 999);
                    }
                    else if ((float)kv.Key.GetValue(kv.Value) < 900f) kv.Key.SetValue(kv.Value, 999f);
                }
                catch { }
            }
        }
    }

    public static class VipAdmin
    {
        public static bool Spoof;

        public static void Toggle()
        {
            Spoof = !Spoof;
            if (Spoof) Apply();
        }

        static void Apply()
        {
            var local = Rigs.Local;
            if (local != null)
            {
                foreach (var mb in local.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    foreach (var fi in mb.GetType().GetFields(R.All))
                        if (fi.FieldType == typeof(bool) && R.NameHas(fi.Name, R.VipFields))
                            try { fi.SetValue(mb, true); } catch { }
                }
            }
            var pn = R.Photon();
            if (pn == null) return;
            try
            {
                var lp = pn.GetProperty("LocalPlayer")?.GetValue(null);
                if (lp == null) return;
                var htType = R.FindTypeName("ExitGames.Client.Photon.Hashtable");
                if (htType == null) return;
                var ht = Activator.CreateInstance(htType);
                var idx = htType.GetProperty("Item");
                idx.SetValue(ht, true, new object[] { "vip" });
                idx.SetValue(ht, true, new object[] { "isVip" });
                lp.GetType().GetMethod("SetCustomProperties")?.Invoke(lp, new object[] { ht, null, null });
            }
            catch { }
        }

        public static void ForceMonster(string nick)
        {
            foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (mb == null) continue;
                foreach (var m in mb.GetType().GetMethods(R.All))
                {
                    if (!R.NameHas(m.Name, R.AdminMethods)) continue;
                    var p = m.GetParameters();
                    if (p.Length != 1 || p[0].ParameterType != typeof(string)) continue;
                    try { m.Invoke(mb, new object[] { nick }); return; } catch { }
                }
            }
        }
    }

    public static class Config
    {
        static string Path { get { return System.IO.Path.Combine(MelonUtils.UserDataDirectory, "gilla_menu.cfg"); } }

        public static void Save()
        {
            var f = Main.F;
            System.IO.File.WriteAllText(Path, string.Join(";", new string[]
            {
                f.speed.ToString(), f.fly.ToString(), f.fastFly.ToString(), f.noclip.ToString(),
                f.esp.ToString(), f.espPlayers.ToString(), f.espShapes.ToString(), f.espMonster.ToString(), f.espOres.ToString(),
                f.bolts.ToString(), f.longArms.ToString(), f.nametags.ToString(),
                f.speedMult.ToString(), f.flySpeed.ToString(), f.espDist.ToString()
            }));
        }

        public static void Load()
        {
            if (!System.IO.File.Exists(Path)) return;
            var p = System.IO.File.ReadAllText(Path).Split(';');
            if (p.Length < 15) return;
            var f = Main.F;
            f.speed = bool.Parse(p[0]); f.fly = bool.Parse(p[1]); f.fastFly = bool.Parse(p[2]); f.noclip = bool.Parse(p[3]);
            f.esp = bool.Parse(p[4]); f.espPlayers = bool.Parse(p[5]); f.espShapes = bool.Parse(p[6]); f.espMonster = bool.Parse(p[7]); f.espOres = bool.Parse(p[8]);
            f.bolts = bool.Parse(p[9]); f.longArms = bool.Parse(p[10]); f.nametags = bool.Parse(p[11]);
            f.speedMult = float.Parse(p[12]); f.flySpeed = float.Parse(p[13]); f.espDist = float.Parse(p[14]);
        }
    }
}
