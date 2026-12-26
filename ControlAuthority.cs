using System;
using System.Collections.Generic;
using UnityEngine;

namespace WTMouseAimFlight
{
    /// <summary>
    /// Works out how hard the craft can turn: full-stick angular acceleration on each axis (rad/s^2).
    /// Control surfaces are computed here because stock ModuleControlSurface.GetPotentialTorque multiplies
    /// by the part's position twice; other torque sources use the stock interface.
    /// </summary>
    class ControlAuthority
    {
        readonly List<ModuleControlSurface> surfaces = new List<ModuleControlSurface>();
        readonly List<ITorqueProvider> others = new List<ITorqueProvider>();
        int partCount = -1;
        Vector3 smoothed;   // x = pitch, y = roll, z = yaw
        bool primed;

        public Vector3 Current { get { return smoothed; } }

        public void Clear() { surfaces.Clear(); others.Clear(); partCount = -1; primed = false; }

        public void Update(Vessel v, float dt)
        {
            if (v.parts.Count != partCount) Scan(v);

            Transform frame = v.ReferenceTransform;
            Vector3 com = v.CoM, torque = Vector3.zero;
            for (int i = surfaces.Count - 1; i >= 0; i--)
            {
                ModuleControlSurface s = surfaces[i];
                if (s == null || s.part == null || s.part.Rigidbody == null) continue;
                Vector3 swing;
                try { swing = (s.GetPotentialLift(true) - s.GetPotentialLift(false)) * 0.5f; }
                catch (Exception e) { Drop(s, e); surfaces.RemoveAt(i); continue; }
                Vector3 t = frame.InverseTransformDirection(Vector3.Cross(s.part.Rigidbody.worldCenterOfMass - com, swing));
                if (!s.ignorePitch) torque.x += Mathf.Abs(t.x);
                if (!s.ignoreRoll) torque.y += Mathf.Abs(t.y);
                if (!s.ignoreYaw) torque.z += Mathf.Abs(t.z);
            }
            for (int i = others.Count - 1; i >= 0; i--)
            {
                var module = others[i] as PartModule;
                if (module == null || !module.isEnabled) continue;
                Vector3 pos, neg;
                try { others[i].GetPotentialTorque(out pos, out neg); }
                catch (Exception e) { Drop(module, e); others.RemoveAt(i); continue; }
                torque.x += (Mathf.Abs(pos.x) + Mathf.Abs(neg.x)) * 0.5f;
                torque.y += (Mathf.Abs(pos.y) + Mathf.Abs(neg.y)) * 0.5f;
                torque.z += (Mathf.Abs(pos.z) + Mathf.Abs(neg.z)) * 0.5f;
            }

            Vector3 moi = v.MOI;
            var now = new Vector3(Safe(torque.x, moi.x), Safe(torque.y, moi.y), Safe(torque.z, moi.z));
            smoothed = primed ? Vector3.Lerp(smoothed, now, 1f - Mathf.Exp(-3f * dt)) : now;
            primed = true;
        }

        // An exception here would stop the whole craft's controls, so a misbehaving part is skipped instead.
        static void Drop(PartModule m, Exception e)
        {
            Debug.LogWarning("[WTMouseAimFlight] Ignoring torque from " + m.moduleName + ": " + e.Message);
        }

        void Scan(Vessel v)
        {
            surfaces.Clear(); others.Clear();
            partCount = v.parts.Count;
            for (int i = 0; i < v.parts.Count; i++)
            {
                PartModuleList modules = v.parts[i].Modules;
                for (int j = 0; j < modules.Count; j++)
                {
                    var surface = modules[j] as ModuleControlSurface;
                    if (surface != null) { surfaces.Add(surface); continue; }
                    var provider = modules[j] as ITorqueProvider;
                    if (provider != null) others.Add(provider);
                }
            }
        }

        static float Safe(float torque, float inertia)
        {
            float a = torque / Mathf.Max(inertia, 0.001f);
            return float.IsNaN(a) || float.IsInfinity(a) ? 0f : a;
        }
    }
}
