using UnityEngine;

/// <summary>
/// Minimal CharacterController FPS rig. Legacy Input Manager only - no package dependencies.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Walking speed in metres per second.")]
    public float walkSpeed = 4.5f;

    [Tooltip("Speed while holding Shift. Set equal to walkSpeed to disable sprinting.")]
    public float sprintSpeed = 7.2f;

    [Tooltip("How quickly the player reaches target speed. Higher = snappier, less slidey.")]
    public float acceleration = 18f;

    [Tooltip("Jump height in metres. Set to 0 to remove jumping.")]
    public float jumpHeight = 1.0f;

    public float gravity = -22f;

    [Header("Look")]
    [Tooltip("Degrees of rotation per unit of mouse movement.")]
    public float mouseSensitivity = 2.2f;

    [Tooltip("How far up/down the camera can look, in degrees.")]
    public float pitchClamp = 85f;

    [Header("Bindings")]
    [Tooltip("Read Unity's Horizontal/Vertical axes as well as the explicit keys below. This picks " +
             "up arrow keys, numpad-style D-pads and analog sticks for free. Turn off only if an " +
             "axis is misbehaving.")]
    public bool useInputAxes = true;

    [Tooltip("Any of these moves forward. Add whatever your keypad's thumbpad actually sends.")]
    public KeyCode[] forwardKeys = { KeyCode.W, KeyCode.UpArrow, KeyCode.Keypad8 };

    [Tooltip("Any of these moves back.")]
    public KeyCode[] backKeys = { KeyCode.S, KeyCode.DownArrow, KeyCode.Keypad5, KeyCode.Keypad2 };

    [Tooltip("Any of these strafes left.")]
    public KeyCode[] leftKeys = { KeyCode.A, KeyCode.LeftArrow, KeyCode.Keypad4 };

    [Tooltip("Any of these strafes right.")]
    public KeyCode[] rightKeys = { KeyCode.D, KeyCode.RightArrow, KeyCode.Keypad6 };

    [Tooltip("Any of these sprints.")]
    public KeyCode[] sprintKeys = { KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl };

    [Tooltip("Any of these jumps.")]
    public KeyCode[] jumpKeys = { KeyCode.Space, KeyCode.LeftAlt };

    [HideInInspector] public Camera cam;

    /// <summary>Pitched by mouse look. The camera is a child of this so camera shake can offset
    /// the camera freely without fighting the look code.</summary>
    [HideInInspector] public Transform lookPivot;

    CharacterController cc;
    Vector3 velocity;
    Vector3 horizontalVel;
    float pitch;
    bool grounded;

    public bool IsSprinting { get; private set; }
    public static bool CursorLocked { get; private set; }
    public static bool CursorCaptureBlocked { get; set; }

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (cam == null) cam = GetComponentInChildren<Camera>();
        if (lookPivot == null && cam != null) lookPivot = cam.transform.parent != null ? cam.transform.parent : cam.transform;
    }

    void Start() => LockCursor(true);

    public static void LockCursor(bool locked)
    {
        if (locked && CursorCaptureBlocked) locked = false;
        CursorLocked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void Update()
    {
        HandleCursor();

        if (GameManager.Instance != null && !GameManager.Instance.AcceptsGameplayInput)
        {
            // Still apply gravity so the player does not float during the end screen.
            return;
        }

        if (CursorLocked) Look();
        Move();
    }

    void HandleCursor()
    {
        if (CursorCaptureBlocked)
        {
            if (CursorLocked) LockCursor(false);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
            LockCursor(!CursorLocked);

        // Clicking back into the window recaptures the mouse.
        if (!CursorLocked && Input.GetMouseButtonDown(0)
            && (GameManager.Instance == null || GameManager.Instance.AcceptsGameplayInput))
            LockCursor(true);
    }

    void Look()
    {
        float mx = Input.GetAxisRaw("Mouse X") * mouseSensitivity;
        float my = Input.GetAxisRaw("Mouse Y") * mouseSensitivity;

        transform.Rotate(0f, mx, 0f, Space.Self);

        pitch = Mathf.Clamp(pitch - my, -pitchClamp, pitchClamp);
        if (lookPivot != null)
            lookPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void Move()
    {
        grounded = cc.isGrounded;
        if (grounded && velocity.y < 0f) velocity.y = -2f;

        float h = ReadMoveAxis("Horizontal", rightKeys, leftKeys);
        float v = ReadMoveAxis("Vertical", forwardKeys, backKeys);

        Vector3 wish = transform.right * h + transform.forward * v;
        // Clamp rather than normalise, so a partially tilted analog stick still walks slowly.
        if (wish.sqrMagnitude > 1f) wish.Normalize();

        IsSprinting = AnyKey(sprintKeys);
        float speed = IsSprinting ? sprintSpeed : walkSpeed;

        horizontalVel = Vector3.MoveTowards(horizontalVel, wish * speed, acceleration * Time.deltaTime);

        if (jumpHeight > 0f && grounded && AnyKeyDown(jumpKeys))
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

        velocity.y += gravity * Time.deltaTime;

        Vector3 motion = horizontalVel + Vector3.up * velocity.y;
        cc.Move(motion * Time.deltaTime);
    }

    /// <summary>Head-bob-ish speed factor used by the HUD / camera shake for feel.</summary>
    public float SpeedFraction => horizontalVel.magnitude / Mathf.Max(0.01f, sprintSpeed);

    // ---------------------------------------------------------------- input helpers

    // Unity throws if an axis is not defined in the Input Manager. Check once, then fall back to
    // the explicit key lists forever rather than throwing every frame.
    static bool axesUsable = true;

    /// <summary>
    /// Combines Unity's named axis (which covers WASD, arrow keys and analog sticks by default)
    /// with explicit key lists, so an unusual keypad can be handled by adding a KeyCode in the
    /// Inspector rather than editing code.
    /// </summary>
    float ReadMoveAxis(string axisName, KeyCode[] positive, KeyCode[] negative)
    {
        float value = 0f;

        if (useInputAxes && axesUsable)
        {
            try { value = Input.GetAxisRaw(axisName); }
            catch (System.Exception) { axesUsable = false; value = 0f; }
        }

        // Only consult the key lists when the axis is idle, so we never double-count.
        if (Mathf.Abs(value) < 0.01f)
        {
            if (AnyKey(positive)) value += 1f;
            if (AnyKey(negative)) value -= 1f;
        }

        return Mathf.Clamp(value, -1f, 1f);
    }

    static bool AnyKey(KeyCode[] keys)
    {
        if (keys == null) return false;
        for (int i = 0; i < keys.Length; i++)
            if (keys[i] != KeyCode.None && Input.GetKey(keys[i])) return true;
        return false;
    }

    static bool AnyKeyDown(KeyCode[] keys)
    {
        if (keys == null) return false;
        for (int i = 0; i < keys.Length; i++)
            if (keys[i] != KeyCode.None && Input.GetKeyDown(keys[i])) return true;
        return false;
    }
}
