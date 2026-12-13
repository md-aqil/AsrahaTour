using UnityEngine;
using Unity.XR.CoreUtils;

namespace AsrahaTour.VR
{
    /// Logs one-shot runtime state to adb logcat so on-device invisibility can be diagnosed.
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

                var body = GameObject.Find("MovementBody");
                if (body != null)
                {
                    s += " body=" + Pos(body.transform.position) + " active=" + body.activeInHierarchy;
                    var rends = body.GetComponentsInChildren<SkinnedMeshRenderer>(false);
                    int vis = 0;
                    Bounds b = new Bounds(body.transform.position, Vector3.zero);
                    bool first = true;
                    foreach (var r in rends)
                    {
                        if (r.isVisible) vis++;
                        var rb = r.bounds;
                        if (first) { b = rb; first = false; } else b.Encapsulate(rb);
                    }
                    s += " rends=" + rends.Length + "/" + vis + "visible meshBounds=" + CenterSize(b);
                }
                else s += " body=NULL";

                s += " birds=" + (GameObject.Find("BirdFlock") != null ? Pos(GameObject.Find("BirdFlock").transform.position) : "NULL");
                s += " eagle=" + (GameObject.Find("Eagle") != null ? Pos(GameObject.Find("Eagle").transform.position) : "NULL");

                var mgr = AsrahaTourManager.Instance;
                s += " tourActive=" + (mgr != null ? mgr.IsTourActive.ToString() : "noMgr");

                Debug.Log(s);
            }
            catch (System.Exception e)
            {
                Debug.Log("[AsrahaDiag] failed: " + e.Message);
            }
        }

        private static string Pos(Vector3 v) { return "(" + v.x.ToString("F1") + "," + v.y.ToString("F1") + "," + v.z.ToString("F1") + ")"; }
        private static string CenterSize(Bounds b) { return "(" + b.center.x.ToString("F1") + "," + b.center.y.ToString("F1") + "," + b.center.z.ToString("F1") + " s" + b.size.x.ToString("F0") + ")"; }
    }
}
