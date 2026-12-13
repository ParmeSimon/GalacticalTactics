using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GalacticTactics.View
{
    /// <summary>
    /// Caméra de la carte : glisser pour se déplacer, pincer / molette pour zoomer, toucher pour sélectionner.
    /// Fonctionne au doigt (iPhone) et à la souris (éditeur).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraController : MonoBehaviour
    {
        public event Action<Vector2> OnTap;

        public float minSize = 5f;
        public float maxSize = 40f;

        Camera cam;
        Rect bounds;
        Vector2 pressPos;
        Vector3 lastMouse;
        bool pressOverUI, dragging, multiTouch;
        Vector3? focusTarget;
        float? zoomTarget;

        float DragThreshold => Screen.dpi > 0 ? Screen.dpi * 0.08f : 12f;

        void Awake() => cam = GetComponent<Camera>();

        public void Setup(Rect galaxyBounds)
        {
            bounds = galaxyBounds;
            maxSize = Mathf.Max(galaxyBounds.height * 0.6f, galaxyBounds.width / cam.aspect * 0.6f);
            cam.orthographicSize = Mathf.Clamp(16f, minSize, maxSize); // le radar de la capitale tient à l'écran
        }

        public void FocusOn(Vector2 world, bool instant = false, float? zoom = null)
        {
            zoomTarget = zoom.HasValue ? Mathf.Clamp(zoom.Value, minSize, maxSize) : null;
            var p = new Vector3(world.x, world.y, transform.position.z);
            if (instant) { transform.position = p; Clamp(); focusTarget = null; }
            else focusTarget = p;
        }

        void Update()
        {
            if (Input.touchCount > 0) HandleTouch();
            else HandleMouse();

            if (focusTarget.HasValue)
            {
                transform.position = Vector3.Lerp(transform.position, focusTarget.Value, Time.deltaTime * 6f);
                if ((transform.position - focusTarget.Value).sqrMagnitude < 0.01f) focusTarget = null;
                Clamp();
            }
            if (zoomTarget.HasValue)
            {
                cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, zoomTarget.Value, Time.deltaTime * 5f);
                if (Mathf.Abs(cam.orthographicSize - zoomTarget.Value) < 0.02f) { cam.orthographicSize = zoomTarget.Value; zoomTarget = null; }
            }
        }

        static bool IsOverUI(int pointerId = -1) =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(pointerId);

        void HandleMouse()
        {
            var mouse = Input.mousePosition;
            if (Input.GetMouseButtonDown(0))
            {
                pressPos = mouse;
                lastMouse = mouse;
                pressOverUI = IsOverUI();
                dragging = false;
            }
            else if (Input.GetMouseButton(0) && !pressOverUI)
            {
                if (((Vector2)mouse - pressPos).magnitude > DragThreshold) dragging = true;
                if (dragging) Pan(mouse - lastMouse);
                lastMouse = mouse;
            }
            else if (Input.GetMouseButtonUp(0))
            {
                if (!pressOverUI && !dragging) OnTap?.Invoke(mouse);
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f && !IsOverUI())
                ZoomAt(mouse, Mathf.Pow(0.88f, scroll));
        }

        void HandleTouch()
        {
            if (Input.touchCount == 1)
            {
                var t = Input.GetTouch(0);
                switch (t.phase)
                {
                    case TouchPhase.Began:
                        pressPos = t.position;
                        pressOverUI = IsOverUI(t.fingerId);
                        dragging = false;
                        multiTouch = false;
                        break;
                    case TouchPhase.Moved:
                        if (pressOverUI || multiTouch) break;
                        if ((t.position - pressPos).magnitude > DragThreshold) dragging = true;
                        if (dragging) Pan(t.deltaPosition);
                        break;
                    case TouchPhase.Ended:
                        if (!pressOverUI && !dragging && !multiTouch) OnTap?.Invoke(t.position);
                        break;
                }
                return;
            }

            // Deux doigts : pincer pour zoomer + déplacer.
            multiTouch = true;
            if (pressOverUI) return;
            var a = Input.GetTouch(0);
            var b = Input.GetTouch(1);
            var prevA = a.position - a.deltaPosition;
            var prevB = b.position - b.deltaPosition;
            float prevDist = (prevA - prevB).magnitude, curDist = (a.position - b.position).magnitude;
            var mid = (a.position + b.position) * 0.5f;
            var prevMid = (prevA + prevB) * 0.5f;
            if (curDist > 1f && prevDist > 1f) ZoomAt(mid, prevDist / curDist);
            Pan(mid - prevMid);
        }

        void Pan(Vector2 screenDelta)
        {
            focusTarget = null;
            zoomTarget = null;
            float unitsPerPixel = cam.orthographicSize * 2f / Screen.height;
            transform.position -= new Vector3(screenDelta.x, screenDelta.y, 0) * unitsPerPixel;
            Clamp();
        }

        void ZoomAt(Vector2 screenPos, float factor)
        {
            zoomTarget = null;
            var before = cam.ScreenToWorldPoint(screenPos);
            cam.orthographicSize = Mathf.Clamp(cam.orthographicSize * factor, minSize, maxSize);
            var after = cam.ScreenToWorldPoint(screenPos);
            transform.position += before - after;
            Clamp();
        }

        void Clamp()
        {
            if (bounds.width <= 0) return;
            var p = transform.position;
            p.x = Mathf.Clamp(p.x, bounds.xMin, bounds.xMax);
            p.y = Mathf.Clamp(p.y, bounds.yMin, bounds.yMax);
            transform.position = p;
        }
    }
}
