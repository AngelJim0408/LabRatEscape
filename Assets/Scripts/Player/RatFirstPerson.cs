using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// First-person view for the rat. Add to the Rat prefab (root, next to RatController).
/// Mouse turns the rat (yaw) and tilts the camera (pitch). Hides the rat's own model.
/// RatController must move relative to the rat's facing (see the one-line edit in the guide).
/// </summary>
public class RatFirstPerson : MonoBehaviour
{
    public float lookSensitivity = 0.12f;      // degrees per mouse pixel
    public float maxPitch = 70f;
    public float eyeHeight = 0.1f;      // metres above the floor
    public float eyeForward = 0.1f;     // metres in front of the rat's centre
    public float nearClip = 0.03f;
    public bool hideOwnModel = true;
    public bool lockCursor = true;

    Camera cam;
    public float pushForce = 6f;       // how hard the rat shoves loose rigidbodies (e.g. the rolling cart)
    float pitch, yaw;
    int skipFrames = 3;

    void Awake()
    {
        // James's prefab has a dynamic Rigidbody + a 1 m sphere collider next to the CharacterController.
        // That makes the rat roll/tilt (which tilts the camera), so make it behave like a pure CharacterController.
        var rb = GetComponent<Rigidbody>();
        if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
        foreach (var c in GetComponents<Collider>())
            if (!(c is CharacterController)) c.enabled = false;
        yaw = transform.eulerAngles.y;
    }

    void Start()
    {
        foreach (var c in GetComponentsInChildren<Camera>(true))
            if (c.CompareTag("MainCamera")) { cam = c; break; }
        if (cam == null) cam = GetComponentInChildren<Camera>();
        foreach (var c in GetComponentsInChildren<Camera>(true))
            if (c != cam) c.gameObject.SetActive(false);
        if (cam != null)
        {
            var cc = GetComponent<CharacterController>();
            float half = cc != null ? cc.height * 0.5f : 0.2f;
            cam.transform.localPosition = new Vector3(0f, eyeHeight - half, eyeForward);
            cam.transform.localRotation = Quaternion.identity;
            cam.nearClipPlane = nearClip;
        }
        if (hideOwnModel)
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        if (lockCursor) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }

    void Update()
    {
        if (cam == null) return;
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null) return;
        Vector2 d = Mouse.current.delta.ReadValue() * lookSensitivity;
#else
        Vector2 d = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * lookSensitivity * 10f;
#endif
        if (skipFrames > 0) { skipFrames--; d = Vector2.zero; }   // ignore the first-frame mouse jump
        yaw += d.x;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);        // always upright
        pitch = Mathf.Clamp(pitch - d.y, -maxPitch, maxPitch);
        cam.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    // CharacterControllers don't push rigidbodies by themselves, so do it here.
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        var rb = hit.collider.attachedRigidbody;
        if (rb == null || rb.isKinematic) return;
        if (hit.moveDirection.y < -0.3f) return;               // standing on it, not pushing it
        Vector3 dir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z).normalized;
        rb.AddForce(dir * pushForce, ForceMode.Impulse);
    }

    void OnGUI()
    {
        GUI.Label(new Rect(12, Screen.height - 30, 700, 24),
            "WASD move   Space jump   Mouse look   E pick up / drop   Q eat cheese   Esc free cursor");
    }

    void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
}
