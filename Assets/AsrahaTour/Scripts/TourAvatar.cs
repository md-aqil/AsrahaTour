using UnityEngine;
using Unity.XR.CoreUtils;

namespace AsrahaTour.VR
{
    /// Lightweight placeholder avatar: torso hangs under the camera, hands follow the controllers.
    /// No packages, no body tracking — swap for the user's FBX character later
    /// (see CHARACTER-NOTES.md for why the previous rigged character was invisible).
    public sealed class TourAvatar : MonoBehaviour
    {
        private static TourAvatar instance;

        public static void EnsureInstance()
        {
            if (instance != null) return;
            var go = new GameObject("DefaultAvatar");
            instance = go.AddComponent<TourAvatar>();
        }

        private XROrigin origin;
        private Camera cam;
        private Transform torso, leftArm, rightArm, leftHand, rightHand;
        private Transform leftCtrl, rightCtrl;

        private void Awake()
        {
            var torsoMat = new Material(Shader.Find("Unlit/Color"));
            torsoMat.color = new Color(0.16f, 0.18f, 0.24f);
            var handMat = new Material(Shader.Find("Unlit/Color"));
            handMat.color = new Color(0.85f, 0.68f, 0.35f);

            torso = BuildPart("Torso", PrimitiveType.Capsule, torsoMat, new Vector3(0.34f, 0.5f, 0.24f), transform);
            leftArm = BuildPart("ArmL", PrimitiveType.Capsule, torsoMat, Vector3.one, transform);
            rightArm = BuildPart("ArmR", PrimitiveType.Capsule, torsoMat, Vector3.one, transform);
            leftHand = BuildPart("HandL", PrimitiveType.Cube, handMat, new Vector3(0.07f, 0.05f, 0.11f), transform);
            rightHand = BuildPart("HandR", PrimitiveType.Cube, handMat, new Vector3(0.07f, 0.05f, 0.11f), transform);
        }

        private static Transform BuildPart(string name, PrimitiveType type, Material mat, Vector3 scale, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // The avatar must never collide with the player capsule, broom, or rings.
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go.transform;
        }

        private void Update()
        {
            if (origin == null)
            {
                origin = FindAnyObjectByType<XROrigin>();
                if (origin != null) ResolveControllers();
            }
            if (origin == null) return;
            if (cam == null) { cam = Camera.main; if (cam == null) return; }

            Vector3 camPos = cam.transform.position;
            Vector3 fwdFlat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwdFlat.sqrMagnitude < 0.001f) fwdFlat = Vector3.forward;
            fwdFlat.Normalize();
            Vector3 rightFlat = Vector3.Cross(Vector3.up, fwdFlat) * -1f;

            // Torso: top edge 0.15 m below the camera so the view is never blocked.
            torso.position = new Vector3(camPos.x, camPos.y - 0.65f, camPos.z);
            torso.rotation = Quaternion.LookRotation(fwdFlat, Vector3.up);

            Vector3 shoulderL = camPos + rightFlat * -0.22f + Vector3.down * 0.22f;
            Vector3 shoulderR = camPos + rightFlat * 0.22f + Vector3.down * 0.22f;
            Vector3 handL = leftCtrl != null ? leftCtrl.position : shoulderL + fwdFlat * 0.35f + Vector3.down * 0.15f;
            Vector3 handR = rightCtrl != null ? rightCtrl.position : shoulderR + fwdFlat * 0.35f + Vector3.down * 0.15f;

            PlaceArm(leftArm, shoulderL, handL, leftHand);
            PlaceArm(rightArm, shoulderR, handR, rightHand);
        }

        private void PlaceArm(Transform arm, Vector3 shoulder, Vector3 hand, Transform handVisual)
        {
            Vector3 delta = hand - shoulder;
            float len = delta.magnitude;
            if (len > 0.01f)
            {
                arm.position = (shoulder + hand) * 0.5f;
                arm.rotation = Quaternion.FromToRotation(Vector3.up, delta / len);
                // Unit capsule is 2 m tall; y-scale = len / 2 keeps the capsule exactly shoulder-to-hand.
                arm.localScale = new Vector3(0.09f, Mathf.Max(len * 0.5f, 0.05f), 0.09f);
            }
            if (handVisual != null)
            {
                handVisual.position = hand;
                handVisual.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
            }
        }

        private void ResolveControllers()
        {
            foreach (var t in origin.GetComponentsInChildren<Transform>(true))
            {
                if (leftCtrl == null && t.name.Contains("LeftHand Base")) leftCtrl = t;
                if (rightCtrl == null && t.name.Contains("RightHand Base")) rightCtrl = t;
            }
        }
    }
}
