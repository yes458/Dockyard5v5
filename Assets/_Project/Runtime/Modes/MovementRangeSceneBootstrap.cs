using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16, level0 corrupted).
    /// <summary>
    /// The real Movement_Range scene's runtime half: a fly camera for
    /// looking the stations over (WASD plus Q/E, right mouse held to
    /// look, Shift for speed), Dockyard_Test's terms. It is a test rig,
    /// not the player - no capsule and no weapons; the exe's menu
    /// button is where the range is judged on foot, with the debug
    /// panel and the one-click stop test.
    /// </summary>
    public sealed class MovementRangeSceneBootstrap : MonoBehaviour
    {
        [SerializeField] private Camera _camera;

        private float _yaw;
        private float _pitch;

        public void Configure(Camera sceneCamera)
        {
            _camera = sceneCamera;
        }

        private void Awake()
        {
            if (_camera == null)
            {
                Debug.LogError("[MovementRange] Test scene has no camera; " +
                    "regenerate it with SetupProject.");
                enabled = false;
                return;
            }
            _yaw = _camera.transform.eulerAngles.y;
            Debug.Log("[MovementRange] Scene rig: WASD/QE fly, right " +
                "mouse look, Shift fast. On foot is the exe's 移动测试场.");
        }

        private void Update()
        {
            if (_camera == null)
                return;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * 0.12f;
                _pitch = Mathf.Clamp(_pitch - delta.y * 0.12f, -89f, 89f);
            }
            _camera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            if (keyboard == null)
                return;
            Vector3 move = Vector3.zero;
            Transform at = _camera.transform;
            if (keyboard.wKey.isPressed) move += at.forward;
            if (keyboard.sKey.isPressed) move -= at.forward;
            if (keyboard.dKey.isPressed) move += at.right;
            if (keyboard.aKey.isPressed) move -= at.right;
            if (keyboard.eKey.isPressed) move += Vector3.up;
            if (keyboard.qKey.isPressed) move -= Vector3.up;
            float speed = keyboard.leftShiftKey.isPressed ? 30f : 9f;
            at.position += move.normalized * speed * Time.unscaledDeltaTime;
        }
    }
}
