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

            bool x = false, y = false
