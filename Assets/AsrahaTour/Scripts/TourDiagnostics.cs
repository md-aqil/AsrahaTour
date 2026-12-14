using System.Reflection;
using UnityEngine;
using Unity.XR.CoreUtils;

namespace AsrahaTour.VR
{
    /// Logs one-shot runtime state to adb logcat so on-device invisibility and dead locomotion can be diagnosed.
    public sealed class TourDiagnostics : MonoBehaviour
    {
        private static TourDiagnostics instance;

        public static void EnsureInstance()
        {
            if (instance != null) return;
            var go = new GameObject("TourDiagnostics");
            instance = go.AddComponent<TourDiagnostics>();
        }

        private void Start()
        {
            DontDestroyOnLoad(gameObject);
            Dump();
            Invoke(nameof(Dump), 6f);
            Invoke(nameof(Dump), 20f);
        }

        private void Dump()
        {
            try
            {
                string s = "[AsrahaDiag] ";
                var cam = Camera.main;
                s += "cam=" + (cam != null ? Pos(cam.transform.position) : "NULL");
                var origin = FindAnyObjectByType<XROrigin>();
                s += " origin=" + (origin != null ? Pos(origin.transform.position) : "NULL");

                var fit = FindAnyObjectByType<TourVillageFit>();
                s += " bounds=" + (fit != null ? CenterSize(fit.WorldBounds) : "NULL");

                s += " birds=" + (GameObject.Find("BirdFlock") != null ? Pos(GameObject.Find("BirdFlock").transform.position) : "NULL");
                s += " eagle=" + (GameObject.Find("Eagle") != null ? Pos(GameObject.Find("Eagle").transform.position) : "NULL");

                var mgr = AsrahaTourManager.Instance;
                s += " tourActive=" + (mgr != null ? mgr.IsTourActive.ToString() : "noMgr");

                s += " | input:";
                try
                {
                    var devices = UnityEngine.InputSystem.InputSystem.devices;
                    s += "devices=" + devices.Count;
                    int xr = 0;
                    foreach (var d in devices) if (d.name.ToLower().Contains("xr")) xr++;
                    s += "(xr=" + xr + ")";
                }
                catch (System.Exception e) { s += "devicesErr=" + e.Message; }

                s += " | loco:";
                var comp = FindLoco(origin);
                s += " " + comp;

                Debug.Log(s);
                // persistentDataPath is app-internal on Android (not adb-readable); the external
                // files dir is, so write there too for direct `adb shell cat` access.
                try { System.IO.File.AppendAllText("/sdcard/Android/data/com.asrahavr.asrahatour/files/asraha-diag.txt", s + "\n"); } catch { }
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "asraha-diag.txt"), s + "\n"); } catch { }
            }
            catch (System.Exception e)
            {
                Debug.Log("[AsrahaDiag] failed: " + e.Message);
            }
        }

        private static string FindLoco(XROrigin origin)
        {
            if (origin == null) return "originNULL";
            string s = "";
            var cc = origin.GetComponent<CharacterController>();
            if (cc != null)
                s += "cc(h=" + cc.height.ToString("F2") + " c=" + cc.center.y.ToString("F2") + " r=" + cc.radius.ToString("F2") + " en=" + cc.enabled + ")";
            else s += "cc=NULL";

            var behaviour = origin.GetComponentsInChildren<Behaviour>(true);
            foreach (var b in behaviour)
            {
                string tn = b.GetType().Name;
                if (tn == "ContinuousMoveProvider" || tn == "GravityProvider" || tn == "LocomotionMediator" ||
                    tn == "TeleportationProvider" || tn == "InputActionManager" || tn == "CharacterControllerDriver" ||
                    tn == "ActionBasedContinuousMoveProvider" || tn == "DynamicMoveProvider")
                {
                    s += " " + tn + "=" + b.enabled;
                    if (tn == "ContinuousMoveProvider")
                    {
                        try
                        {
                            var f = b.GetType().GetField("m_Move", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (f != null)
                            {
                                var prop = (UnityEngine.InputSystem.InputActionProperty)f.GetValue(b);
                                var act = prop.action;
                                s += "(action=" + (act != null ? act.name + " en=" + act.enabled + " maps=" + act.actionMap.enabled : "NULL") + ")";
                            }
                        }
                        catch (System.Exception e) { s += "(reflectErr=" + e.Message + ")"; }
                    }
                }
            }
            return s;
        }

        private static string Pos(Vector3 v) { return "(" + v.x.ToString("F1") + "," + v.y.ToString("F1") + "," + v.z.ToString("F1") + ")"; }
        private static string CenterSize(Bounds b) { return "(" + b.center.x.ToString("F1") + "," + b.center.y.ToString("F1") + "," + b.center.z.ToString("F1") + " s" + b.size.x.ToString("F0") + ")"; }
    }
}
