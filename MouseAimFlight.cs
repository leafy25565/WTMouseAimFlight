using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

[assembly: AssemblyTitle("WTMouseAimFlight")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: KSPAssembly("WTMouseAimFlight", 1, 0)]

namespace WTMouseAimFlight
{
    /// <summary>
    /// Point the circle, the plane flies there. Only ever touches the local player's active vessel, and only
    /// through the normal control inputs, so Luna Multiplayer syncs it exactly like keyboard flying.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    [DefaultExecutionOrder(10000)]
    public class MouseAimFlight : MonoBehaviour
    {
        const string LmpSpectateLock = "LMP_Spectating";
        const float MaxAimPitch = 85f;

        readonly Instructor instructor = new Instructor();
        readonly ControlAuthority authority = new ControlAuthority();

        Vessel vessel;                  // the vessel our control callbacks are attached to
        MouseAimVesselModule bridge;    // tells BDArmory where we are aiming
        bool active, showWindow, uiHidden, restoreSas;

        // Aim circle, as compass heading / pitch in degrees, so it is unaffected by KSP moving the world origin
        float aimHeading, aimPitch;
        // Camera
        float camHeading, camPitch, savedMinPitch;
        bool cameraOurs, wasFreeLook;
        FlightCamera.Modes savedMode;

        bool pitchHeld, yawHeld, rollHeld, steerHeld;
        bool aiFlying; float nextAiCheck;

        Texture2D ring, cross;
        GUIStyle hint;
        Rect window = new Rect(80, 120, 330, 10);
        int rebinding;                  // 0 none, 1 toggle key, 2 cursor key

        // ------------------------------------------------------------------ life cycle

        void Awake()
        {
            Settings.Load();
            GameEvents.onVesselChange.Add(OnVesselChange);
            GameEvents.onHideUI.Add(OnHideUI);
            GameEvents.onShowUI.Add(OnShowUI);
            Attach(FlightGlobals.ActiveVessel);
        }

        void Start()
        {
            ring = MakeRing(64, 27f, 2.2f);
            cross = MakeCross(32);
            Attach(FlightGlobals.ActiveVessel);
            foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
                if (a.assembly.GetName().Name == "MouseAimFlight")
                    ScreenMessages.PostScreenMessage("WTMouseAimFlight: please remove the old MouseAimFlight mod, the two will fight.", 15f, ScreenMessageStyle.UPPER_CENTER);
        }

        void OnDestroy()
        {
            GameEvents.onVesselChange.Remove(OnVesselChange);
            GameEvents.onHideUI.Remove(OnHideUI);
            GameEvents.onShowUI.Remove(OnShowUI);
            if (active) Deactivate(null);
            Detach();
            if (ring != null) Destroy(ring);
            if (cross != null) Destroy(cross);
        }

        void OnHideUI() { uiHidden = true; }
        void OnShowUI() { uiHidden = false; }
        void OnVesselChange(Vessel v) { Attach(v); }

        void Attach(Vessel v)
        {
            if (v == vessel && v != null) return;
            if (active) Deactivate("Mouse aim off (switched craft)");
            Detach();
            if (v == null || v.isEVA) return;
            vessel = v;
            vessel.OnPreAutopilotUpdate += ReadKeyboard;
            vessel.OnFlyByWire += Fly;
            // Left on the craft for the rest of the scene: BDArmory caches it. It is never saved or synced.
            bridge = vessel.gameObject.GetComponent<MouseAimVesselModule>();
            if (bridge == null) bridge = vessel.gameObject.AddComponent<MouseAimVesselModule>();
            instructor.Reset();
            authority.Clear();
        }

        void Detach()
        {
            if (vessel != null)
            {
                vessel.OnPreAutopilotUpdate -= ReadKeyboard;
                vessel.OnFlyByWire -= Fly;
            }
            if (bridge != null) bridge.Set(false, Vector3.forward);
            bridge = null;
            vessel = null;
        }

        // ------------------------------------------------------------------ on / off

        static bool Spectating { get { return InputLockManager.GetControlLock(LmpSpectateLock) != ControlTypes.None; } }

        void Activate()
        {
            if (vessel == null) return;
            if (Spectating) { Say("Mouse aim: you are spectating this craft"); return; }
            if (!vessel.IsControllable) { Say("Mouse aim: no control of this craft"); return; }
            if (AiIsFlying()) { Say("Mouse aim: turn off the BDArmory AI pilot first"); return; }

            active = true;
            aiFlying = false;
            instructor.Reset();
            SetAim(vessel.ReferenceTransform.up);
            TakeCamera();
            restoreSas = vessel.ActionGroups[KSPActionGroup.SAS];
            if (restoreSas) vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
            Say("Mouse aim ON");
        }

        void Deactivate(string message)
        {
            active = false;
            if (bridge != null) bridge.Set(false, Vector3.forward);
            GiveBackCamera();
            // Only touch SAS on a craft that is still ours to command.
            if (restoreSas && vessel != null && vessel == FlightGlobals.ActiveVessel && !Spectating)
                vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
            restoreSas = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (message != null) Say(message);
        }

        static void Say(string text) { ScreenMessages.PostScreenMessage(text, 2.5f, ScreenMessageStyle.UPPER_CENTER); }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (vessel != FlightGlobals.ActiveVessel) Attach(FlightGlobals.ActiveVessel);
            if (rebinding == 0) Hotkeys();
            if (!active) return;

            if (vessel == null || vessel.state == Vessel.State.DEAD) { Deactivate("Mouse aim off"); return; }
            if (Spectating) { Deactivate("Mouse aim off (spectating)"); return; }
            if (Time.unscaledTime > nextAiCheck)
            {
                nextAiCheck = Time.unscaledTime + 0.5f;
                aiFlying = AiIsFlying();
                if (aiFlying) { Deactivate("Mouse aim off (AI pilot has control)"); return; }
            }

            bool outside = OutsideView;
            bool freeLook = Input.GetMouseButton(1) || CameraMouseLook.MouseLocked;
            if (outside && !CursorFree && !freeLook)
            {
                float zoom = FlightCamera.fetch.mainCamera.fieldOfView / 60f;   // finer aim when zoomed in
                float k = 1.6f * Settings.Sensitivity * zoom;
                aimHeading += Input.GetAxisRaw("Mouse X") * k / Mathf.Max(0.2f, Mathf.Cos(aimPitch * Mathf.Deg2Rad));
                aimPitch += Input.GetAxisRaw("Mouse Y") * k * (Settings.InvertY ? -1f : 1f);
                aimPitch = Mathf.Clamp(aimPitch, -MaxAimPitch, MaxAimPitch);
                aimHeading = Mathf.Repeat(aimHeading, 360f);
            }
            if (outside) MoveCamera(freeLook);
            if (bridge != null) bridge.Set(outside, AimDirection);
        }

        void LateUpdate()
        {
            if (!active) return;
            bool capture = OutsideView && !CursorFree;
            Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !capture;
        }

        void Hotkeys()
        {
            if (GUIUtility.keyboardControl != 0) return;    // typing in a text box (LMP chat, etc.)
            if (!Input.GetKeyDown(Settings.ToggleKey)) return;
            if (MenuOpen) return;
            if (GameSettings.MODIFIER_KEY.GetKey())
            {
                showWindow = !showWindow;
                if (!showWindow) { rebinding = 0; Settings.Save(); }
                return;
            }
            if (active) { Deactivate("Mouse aim OFF"); return; }
            if (MapView.MapIsEnabled || InputLockManager.IsLocked(ControlTypes.PITCH) && !Spectating) return;
            Activate();
        }

        bool CursorFree { get { return showWindow || Input.GetKey(Settings.CursorKey) || MenuOpen; } }

        // Luna Multiplayer never pauses the game, so the Esc menu has to be checked separately.
        static bool MenuOpen { get { return FlightDriver.Pause || (PauseMenu.exists && PauseMenu.isOpen); } }

        static bool OutsideView
        {
            get
            {
                return !MapView.MapIsEnabled && FlightCamera.fetch != null && FlightCamera.fetch.mainCamera != null
                    && CameraManager.Instance != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.Flight;
            }
        }

        // ------------------------------------------------------------------ aim direction

        static Quaternion Horizon { get { return FlightGlobals.GetFoR(FoRModes.SRF_NORTH); } }

        Vector3 AimDirection { get { return Horizon * Quaternion.Euler(-aimPitch, aimHeading, 0f) * Vector3.forward; } }

        void SetAim(Vector3 worldDirection)
        {
            ToAngles(Horizon, worldDirection, out aimHeading, out aimPitch);
            aimPitch = Mathf.Clamp(aimPitch, -MaxAimPitch, MaxAimPitch);
        }

        static void ToAngles(Quaternion frame, Vector3 direction, out float heading, out float pitch)
        {
            Vector3 d = Quaternion.Inverse(frame) * direction.normalized;
            heading = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        // ------------------------------------------------------------------ camera

        void TakeCamera()
        {
            FlightCamera cam = FlightCamera.fetch;
            if (cam == null || cameraOurs || !Settings.CameraFollow) return;
            savedMode = cam.mode;
            savedMinPitch = cam.minPitch;
            if (cam.mode != FlightCamera.Modes.FREE) cam.setMode(FlightCamera.Modes.FREE);
            cam.minPitch = -1.5f;       // let the camera look steeply up during climbs
            ReadCamera(cam);
            wasFreeLook = false;
            cameraOurs = true;
        }

        void GiveBackCamera()
        {
            if (!cameraOurs) return;
            cameraOurs = false;
            FlightCamera cam = FlightCamera.fetch;
            if (cam == null) return;
            cam.minPitch = savedMinPitch;
            cam.camPitch = Mathf.Max(cam.camPitch, savedMinPitch);
            if (cam.mode != savedMode) cam.setMode(savedMode);
        }

        void ReadCamera(FlightCamera cam)
        {
            camHeading = cam.camHdg * Mathf.Rad2Deg;
            camPitch = cam.camPitch * Mathf.Rad2Deg;
        }

        void MoveCamera(bool freeLook)
        {
            if (Settings.CameraFollow != cameraOurs)
            {
                if (cameraOurs) GiveBackCamera(); else TakeCamera();
            }
            FlightCamera cam = FlightCamera.fetch;
            if (!cameraOurs || cam == null) return;
            if (freeLook) { wasFreeLook = true; return; }           // stock camera handles right-drag; circle stays put
            if (wasFreeLook) { ReadCamera(cam); wasFreeLook = false; }

            float wantHeading, wantPitch;
            ToAngles(cam.getReferenceFrame(), AimDirection, out wantHeading, out wantPitch);
            // KSP camera pitch is positive looking down. Sit slightly above so the circle isn't on top of the plane.
            float down = Mathf.Clamp(-wantPitch + Settings.CameraHeight, -84f, 84f);
            float t = 1f - Mathf.Exp(-Settings.CameraSpeed * Time.unscaledDeltaTime);
            camHeading = Mathf.LerpAngle(camHeading, wantHeading, t);
            camPitch = Mathf.Lerp(camPitch, down, t);
            cam.camHdg = camHeading * Mathf.Deg2Rad;
            cam.camPitch = camPitch * Mathf.Deg2Rad;
        }

        // ------------------------------------------------------------------ flying

        /// <summary>Runs before SAS: see which axes the player is holding on the keyboard or joystick.</summary>
        void ReadKeyboard(FlightCtrlState s)
        {
            if (!active) return;
            pitchHeld = Mathf.Abs(s.pitch - s.pitchTrim) > 0.02f;
            yawHeld = Mathf.Abs(s.yaw - s.yawTrim) > 0.02f;
            rollHeld = Mathf.Abs(s.roll - s.rollTrim) > 0.02f;
            steerHeld = Mathf.Abs(s.wheelSteer) > 0.02f;
        }

        void Fly(FlightCtrlState s)
        {
            if (!active || vessel == null || vessel != FlightGlobals.ActiveVessel || vessel.packed) return;
            if (Spectating || !vessel.IsControllable) return;

            float dt = TimeWarp.fixedDeltaTime;
            authority.Update(vessel, dt);

            // KSP reference transform: up = nose, right = right wing, forward = belly.
            Transform t = vessel.ReferenceTransform;
            Vector3 aim = t.InverseTransformDirection(AimDirection);
            Vector3 up = t.InverseTransformDirection((Vector3)vessel.upAxis);
            Vector3 vel = t.InverseTransformDirection((Vector3)vessel.srf_velocity);
            Vector3 spin = vessel.angularVelocity;
            Vector3 power = authority.Current;

            instructor.Response = Settings.Response;
            instructor.MaxAoA = Settings.MaxAoA;
            instructor.MaxG = Settings.MaxG;
            FlightOutput o = instructor.Update(new FlightInput
            {
                AimR = aim.x, AimU = -aim.z, AimF = aim.y,
                UpR = up.x, UpU = -up.z, UpF = up.y,
                VelR = vel.x, VelU = -vel.z, VelF = vel.y,
                PitchRate = -spin.x, RollRate = -spin.y, YawRate = -spin.z,
                PitchAuth = power.x, RollAuth = power.y, YawAuth = power.z,
                Grounded = vessel.LandedOrSplashed,
                PitchHeld = pitchHeld, YawHeld = yawHeld, RollHeld = rollHeld,
                Dt = dt
            });
            if (float.IsNaN(o.Pitch + o.Yaw + o.Roll + o.Steer)) { instructor.Reset(); return; }

            if (!pitchHeld) s.pitch = o.Pitch;
            if (!yawHeld) s.yaw = o.Yaw;
            if (!rollHeld) s.roll = o.Roll;
            if (vessel.LandedOrSplashed && !steerHeld) s.wheelSteer = -o.Steer;   // KSP: positive steer = left
        }

        /// <summary>True if a BDArmory AI pilot is engaged on this craft. Reflection, so BDArmory stays optional.</summary>
        bool AiIsFlying()
        {
            if (vessel == null) return false;
            for (int i = 0; i < vessel.parts.Count; i++)
            {
                PartModuleList modules = vessel.parts[i].Modules;
                for (int j = 0; j < modules.Count; j++)
                {
                    PropertyInfo p = PilotProperty(modules[j].GetType());
                    if (p != null && (bool)p.GetValue(modules[j], null)) return true;
                }
            }
            return false;
        }

        static readonly Dictionary<Type, PropertyInfo> pilotProperties = new Dictionary<Type, PropertyInfo>();
        static PropertyInfo PilotProperty(Type type)
        {
            PropertyInfo p;
            if (pilotProperties.TryGetValue(type, out p)) return p;
            if (type.Namespace != null && type.Namespace.StartsWith("BDArmory"))
            {
                p = type.GetProperty("pilotEnabled", BindingFlags.Public | BindingFlags.Instance);
                if (p != null && p.PropertyType != typeof(bool)) p = null;
            }
            pilotProperties[type] = p;
            return p;
        }

        // ------------------------------------------------------------------ drawing

        void OnGUI()
        {
            if (rebinding != 0) CatchKey();
            if (showWindow && !uiHidden)
            {
                GUI.skin = HighLogic.Skin;
                window = GUILayout.Window(0x574D4146, window, DrawWindow, "Mouse Aim Settings");
            }
            if (Event.current.type != EventType.Repaint || !active || vessel == null || uiHidden || !OutsideView || MenuOpen) return;

            Camera cam = FlightCamera.fetch.mainCamera;
            Vector3 eye = cam.transform.position;
            Draw(cam, eye + vessel.ReferenceTransform.up * 2000f, cross, 22f, new Color(1f, 1f, 1f, 0.75f));
            Draw(cam, eye + AimDirection * 2000f, ring, Settings.CircleSize, new Color(0.55f, 1f, 0.55f, 0.95f));

            if (InputLockManager.IsLocked(ControlTypes.THROTTLE))
            {
                if (hint == null) hint = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 14, normal = { textColor = Color.yellow } };
                GUI.Label(new Rect(0, Screen.height * 0.78f, Screen.width, 24), "A window is under the mouse and blocking keys. Hold " + Settings.CursorKey + " and move it.", hint);
            }
        }

        static void Draw(Camera cam, Vector3 world, Texture2D tex, float size, Color color)
        {
            Vector3 p = cam.WorldToScreenPoint(world);
            if (p.z <= 0f) return;
            var r = new Rect(p.x - size / 2f, Screen.height - p.y - size / 2f, size, size);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, size, size), tex);
            GUI.color = color;
            GUI.DrawTexture(r, tex);
            GUI.color = old;
        }

        void DrawWindow(int id)
        {
            Slider("Mouse sensitivity", ref Settings.Sensitivity, 0.1f, 4f, "0.00");
            Slider("Snappiness", ref Settings.Response, 0.4f, 1.5f, "0.00");
            Slider("Max angle of attack", ref Settings.MaxAoA, 5f, 45f, "0");
            Slider("Max G", ref Settings.MaxG, 2f, 40f, "0");
            Slider("Camera tightness", ref Settings.CameraSpeed, 1f, 20f, "0.0");
            Slider("Circle height above plane", ref Settings.CameraHeight, 0f, 20f, "0");
            Slider("Circle size", ref Settings.CircleSize, 20f, 100f, "0");
            Settings.InvertY = GUILayout.Toggle(Settings.InvertY, "Invert up/down");
            Settings.CameraFollow = GUILayout.Toggle(Settings.CameraFollow, "Camera follows the circle");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(rebinding == 1 ? "press a key..." : "On/off: " + Settings.ToggleKey)) rebinding = 1;
            if (GUILayout.Button(rebinding == 2 ? "press a key..." : "Free cursor: " + Settings.CursorKey)) rebinding = 2;
            GUILayout.EndHorizontal();
            if (active)
            {
                Vector3 a = authority.Current;
                GUILayout.Label(string.Format("Authority  pitch {0:0.0}  roll {1:0.0}  yaw {2:0.0}\nSelf-tune  pitch {3:0%}  roll {4:0%}",
                    a.x, a.y, a.z, instructor.PitchTune, instructor.RollTune));
            }
            if (GUILayout.Button("Save and close")) { showWindow = false; rebinding = 0; Settings.Save(); }
            GUI.DragWindow();
        }

        static void Slider(string label, ref float value, float min, float max, string format)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(170));
            value = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(95));
            GUILayout.Label(value.ToString(format));
            GUILayout.EndHorizontal();
        }

        void CatchKey()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown || e.keyCode == KeyCode.None) return;
            if (e.keyCode != KeyCode.Escape)
            {
                if (rebinding == 1) Settings.ToggleKey = e.keyCode; else Settings.CursorKey = e.keyCode;
            }
            e.Use();
            StartCoroutine(EndRebind());    // next frame, so the new key doesn't trigger right away
        }

        System.Collections.IEnumerator EndRebind() { yield return null; rebinding = 0; }

        static Texture2D MakeRing(int n, float radius, float width)
        {
            return Make(n, (x, y) => Mathf.Clamp01(width * 0.5f + 0.5f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - radius)));
        }

        static Texture2D MakeCross(int n)
        {
            return Make(n, (x, y) =>
            {
                float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
                bool arm = (ax < 1.5f && ay > 5f && ay < 14f) || (ay < 1.5f && ax > 5f && ax < 14f);
                return arm ? 1f : 0f;
            });
        }

        static Texture2D Make(int n, Func<float, float, float> alpha)
        {
            var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(x + 0.5f - n / 2f, y + 0.5f - n / 2f)));
            tex.Apply();
            return tex;
        }
    }
}
