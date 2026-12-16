using UnityEngine;
using UnityEngine.InputSystem;

namespace Wasteland
{
    /// <summary>
    /// Angled top-down RTS camera.
    /// Arrow keys, WASD (in the WASD control scheme; not while Ctrl is held) or the screen edge pan, scroll zooms, [ and ] or middle-mouse drag rotate,
    /// Home (or Space) jumps back to your start area.
    /// </summary>
    public class RtsCamera : MonoBehaviour
    {
        [Header("Angle and zoom")]
        public float pitch = 55f;
        public float yaw = 0f;      // 0 = looking north, map lined up with the screen
        public float distance = 55f;
        public float minDistance = 16f;
        public float maxDistance = 130f;
        public float zoomStep = 8f;
        public float zoomSmoothing = 12f;

        [Header("Panning")]
        public bool edgePan = true;
        public float edgeSize = 10f;
        [Tooltip("Pan speed at the middle zoom level; scales with zoom.")]
        public float panSpeed = 45f;
        public float rotateSpeed = 90f;
        public Vector2 boundsMin = Vector2.zero;
        public Vector2 boundsMax = new Vector2(256f, 256f);

        public Vector3 home;

        Vector3 focus;
        float targetDistance;

        public void LookAt(Vector3 point)
        {
            focus = new Vector3(point.x, 0f, point.z);
            Apply();
        }

        public void ZoomTo(float newDistance)
        {
            targetDistance = Mathf.Clamp(newDistance, minDistance, maxDistance);
        }

        void Start()
        {
            if (targetDistance <= 0f) targetDistance = distance;
            if (focus == Vector3.zero) focus = home;
            Apply();
        }

        void LateUpdate()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            float dt = Time.unscaledDeltaTime;

            Vector3 pan = Vector3.zero;
            if (keyboard != null && !ChatHUD.IsTyping) // typing in chat: keys don't move the camera
            {
                if (keyboard.leftArrowKey.isPressed) pan.x -= 1f;
                if (keyboard.rightArrowKey.isPressed) pan.x += 1f;
                if (keyboard.downArrowKey.isPressed) pan.z -= 1f;
                if (keyboard.upArrowKey.isPressed) pan.z += 1f;
                if (ControlScheme.Wasd && !keyboard.ctrlKey.isPressed && !keyboard.altKey.isPressed)
                {
                    if (keyboard.aKey.isPressed) pan.x -= 1f;
                    if (keyboard.dKey.isPressed) pan.x += 1f;
                    if (keyboard.sKey.isPressed) pan.z -= 1f;
                    if (keyboard.wKey.isPressed) pan.z += 1f;
                }
                if (keyboard.leftBracketKey.isPressed) yaw += rotateSpeed * dt;
                if (keyboard.rightBracketKey.isPressed) yaw -= rotateSpeed * dt;
                if (keyboard.homeKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame) focus = home;
            }

            if (mouse != null && Application.isFocused)
            {
                Vector2 m = mouse.position.ReadValue();
                bool insideWindow = m.x >= 0f && m.y >= 0f && m.x <= Screen.width && m.y <= Screen.height;

                if (edgePan && insideWindow && !mouse.middleButton.isPressed)
                {
                    if (m.x <= edgeSize) pan.x -= 1f;
                    else if (m.x >= Screen.width - edgeSize) pan.x += 1f;
                    if (m.y <= edgeSize) pan.z -= 1f;
                    else if (m.y >= Screen.height - edgeSize) pan.z += 1f;
                }

                if (mouse.middleButton.isPressed) yaw += mouse.delta.ReadValue().x * 0.25f;

                float scroll = mouse.scroll.ReadValue().y;
                if (insideWindow && Mathf.Abs(scroll) > 0.01f)
                    targetDistance = Mathf.Clamp(targetDistance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);
            }

            if (pan.sqrMagnitude > 0f)
            {
                float zoomFactor = distance / ((minDistance + maxDistance) * 0.5f);
                focus += Quaternion.Euler(0f, yaw, 0f) * pan.normalized * panSpeed * zoomFactor * dt;
            }

            distance = Mathf.Lerp(distance, targetDistance, 1f - Mathf.Exp(-zoomSmoothing * dt));
            focus.x = Mathf.Clamp(focus.x, boundsMin.x, boundsMax.x);
            focus.z = Mathf.Clamp(focus.z, boundsMin.y, boundsMax.y);
            Apply();
        }

        void Apply()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.rotation = rotation;
            transform.position = focus - rotation * Vector3.forward * distance;
        }
    }
}
