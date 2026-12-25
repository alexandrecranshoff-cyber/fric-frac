using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FricFrac.View
{
    /// Caméra de maquette (portage de orbit_camera.gd) : perspective à longue focale qui tourne autour
    /// d'un point du plateau. Clic droit glissé : tourner et incliner. Molette enfoncée glissée, flèches
    /// ou ZQSD : déplacer. Molette : zoom. A et E : un sixième de tour. Début : vue de départ.
    public sealed class CameraRig : MonoBehaviour
    {
        public const float ZoomMin = 5f, ZoomMax = 40f, TiltMin = 0.3f, TiltMax = 8f, FieldOfView = 28f;
        public Camera Cam;
        public Vector3 Target;
        public float Angle = 20f, Tilt = 1.1f, Zoom = 26f;
        public Rect Limits = new Rect(0, -21, 26, 21);
        public bool InputOn = true;
        public bool PointerOnUi;
        float shake;
        (Vector3 t, float a, float tilt, float z) home;
        float goalZoom = 26f;
        bool rotating, panning;
        Vector3 lastMouse;
        Coroutine moving;

        public static CameraRig Create(Transform parent)
        {
            var go = new GameObject("Caméra");
            go.tag = "MainCamera";
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = FieldOfView;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.043f, 0.063f, 0.125f);
            go.AddComponent<AudioListener>();
            var rig = go.AddComponent<CameraRig>();
            rig.Cam = cam;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return rig;
        }

        public void SetHome(Vector3 target, float angle, float tilt, float zoom)
        {
            home = (target, angle, tilt, zoom);
            GoHome();
        }

        /// Place la caméra d'un coup, sans glissement du zoom.
        public void Snap(Vector3 target, float angle, float tilt, float zoom) { Target = target; Angle = angle; Tilt = tilt; Zoom = goalZoom = zoom; Refresh(); }

        public void GoHome() { Target = home.t; Angle = home.a; Tilt = home.tilt; Zoom = goalZoom = home.z; Refresh(); }

        public void Shake(float amount) => shake = Mathf.Max(shake, amount);

        public void Refresh()
        {
            Tilt = Mathf.Clamp(Tilt, TiltMin, TiltMax);
            Zoom = Mathf.Clamp(Zoom, ZoomMin, ZoomMax);
            Target.x = Mathf.Clamp(Target.x, Limits.xMin, Limits.xMax);
            Target.z = Mathf.Clamp(Target.z, Limits.yMin, Limits.yMax);
            float aspect = Screen.width / (float)Mathf.Max(Screen.height, 1);
            float height = Zoom * Mathf.Max(1f, (16f / 9f) / aspect);
            float distance = height * 0.5f / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            // Angle compté comme dans Godot (0 : vue depuis le sud, la rue au premier plan).
            float a = Angle * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(a), Tilt, -Mathf.Cos(a)).normalized;
            var jolt = shake > 0f ? Random.insideUnitSphere * shake : Vector3.zero;
            transform.position = Target + dir * distance + jolt;
            transform.rotation = Quaternion.LookRotation(Target - (Target + dir * distance), Vector3.up);
            Cam.nearClipPlane = Mathf.Max(0.5f, distance * 0.3f);
            Cam.farClipPlane = distance + 260f;
        }

        /// Recentre doucement la vue sur un point (pion qui joue).
        public void Focus(Vector3 p, float time = 0.5f, float zoom = -1f)
        {
            if (moving != null) StopCoroutine(moving);
            moving = StartCoroutine(FocusRun(new Vector3(p.x, 0, p.z), time, zoom));
        }

        IEnumerator FocusRun(Vector3 goal, float time, float zoom)
        {
            var from = Target; float z0 = Zoom;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / time)
            {
                float s = t * t * (3 - 2 * t);
                Target = Vector3.Lerp(from, goal, s);
                if (zoom > 0) Zoom = goalZoom = Mathf.Lerp(z0, zoom, s);
                Refresh();
                yield return null;
            }
            Target = goal; if (zoom > 0) Zoom = goalZoom = zoom;
            Refresh();
            moving = null;
        }

        /// Point du sol (hauteur h) sous l'écran.
        public bool Ground(Vector3 screen, float h, out Vector3 hit)
        {
            var ray = Cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, new Vector3(0, h, 0));
            if (plane.Raycast(ray, out float d)) { hit = ray.GetPoint(d); return true; }
            hit = Vector3.zero;
            return false;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool dirty = false;
            if (shake > 0f) { shake = Mathf.Max(0f, shake - dt * 0.8f); dirty = true; }
            if (Mathf.Abs(goalZoom - Zoom) > 0.01f) { Zoom = Mathf.Lerp(Zoom, goalZoom, 1f - Mathf.Exp(-dt * 12f)); dirty = true; }
            if (InputOn)
            {
                float wheel = Input.mouseScrollDelta.y;
                if (wheel != 0f && !PointerOnUi) goalZoom = Mathf.Clamp(goalZoom - wheel * 1.5f * Mathf.Max(goalZoom / 20f, 0.5f), ZoomMin, ZoomMax);
                if (Input.GetKeyDown(KeyCode.A)) { StartCoroutine(Spin(-60f)); }
                if (Input.GetKeyDown(KeyCode.E)) { StartCoroutine(Spin(60f)); }
                if (Input.GetKeyDown(KeyCode.PageUp)) { Tilt *= 1.3f; dirty = true; }
                if (Input.GetKeyDown(KeyCode.PageDown)) { Tilt /= 1.3f; dirty = true; }
                if (Input.GetKeyDown(KeyCode.Home)) GoHome();
                var move = new Vector2(
                    (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.Q) ? 1 : 0),
                    (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) ? 1 : 0));
                if (move != Vector2.zero) { Pan(new Vector2(move.x, -move.y) * 12f * dt * Zoom / 26f); dirty = false; }
                if (Input.GetMouseButtonDown(1) && !PointerOnUi) { rotating = true; lastMouse = Input.mousePosition; }
                if (Input.GetMouseButtonDown(2) && !PointerOnUi) { panning = true; lastMouse = Input.mousePosition; }
                if (!Input.GetMouseButton(1)) rotating = false;
                if (!Input.GetMouseButton(2)) panning = false;
                var d = Input.mousePosition - lastMouse;
                lastMouse = Input.mousePosition;
                if (rotating && d.sqrMagnitude > 0)
                {
                    Angle += d.x * 0.35f;
                    Tilt -= d.y * 0.012f * Mathf.Max(Tilt, 0.5f);
                    dirty = true;
                }
                else if (panning && d.sqrMagnitude > 0) Pan(new Vector2(-d.x, d.y) * Zoom / Mathf.Max(Screen.height, 1));
            }
            if (dirty) Refresh();
        }

        IEnumerator Spin(float by)
        {
            float from = Angle, to = Mathf.Round((Angle + by) / 60f) * 60f;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / 0.3f)
            {
                Angle = Mathf.LerpAngle(from, to, t * t * (3 - 2 * t));
                Refresh();
                yield return null;
            }
            Angle = to; Refresh();
        }

        /// Déplace le point visé : x vers la droite de l'écran, y vers le bas de l'écran.
        void Pan(Vector2 offset)
        {
            var right = transform.right; right.y = 0; right.Normalize();
            var forward = new Vector3(-right.z, 0, right.x);
            float slant = Mathf.Sqrt(1f + Tilt * Tilt) / Tilt;
            Target += right * offset.x - forward * offset.y * slant;
            Refresh();
        }
    }
}
