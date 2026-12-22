using UnityEngine;

// Place this on an anchor above a WindowReceiver. Camera rotation is independent.
// The receiver fits its child inside a 4 x 2.25 rectangle; the anchor scales uniformly.
[ExecuteAlways]
public sealed class SphericalWindow : MonoBehaviour
{
    [SerializeField] string spatialID;
    internal void AssignExpansionIdentity(int slot) => spatialID = "extension-" + slot;
    public string SpatialID => spatialID;

    [Range(-180, 180)] public float horizontalDegrees;
    [Range(-85, 85)] public float verticalDegrees;
    [Min(0.1f)] public float distance = 2f;
    [Min(0.05f)] public float width = 0.9f;

    [Range(-85,85)] public float facingYaw;
    [Range(-85,85)] public float facingPitch;
    // Runtime display state only. Snapshot and undo always read the original width.
    internal bool Magnified { get; private set; }
    internal static float AnchorScale(float width, bool magnified) =>
        Mathf.Max(0.05f, width) * (magnified ? 1.5f : 1f) / 4f;

    internal void SetMagnified(bool magnified)
    {
        Magnified = magnified;
        transform.localScale = Vector3.one * AnchorScale(width, magnified);
    }

    Vector4 previous;
    Vector2 previousFacing;

    public void SetPose(float azimuth, float elevation, float radius, float size, float yaw, float pitch)
    {
        Magnified=false;
        horizontalDegrees=azimuth;
        verticalDegrees=elevation;
        distance=radius;
        width=size;
        facingYaw=yaw;
        facingPitch=pitch;
        Apply();
    }

    void OnEnable() => Apply();

    void LateUpdate()
    {
        if (Settings != previous || previousFacing != new Vector2(facingYaw,facingPitch)) Apply();
    }

    Vector4 Settings => new Vector4(horizontalDegrees, verticalDegrees, distance, width);

    void Apply()
    {
        previous = Settings;
        previousFacing = new Vector2(facingYaw,facingPitch);
        var facing = Quaternion.Euler(-Mathf.Clamp(verticalDegrees, -85f, 85f), horizontalDegrees, 0f);
        transform.localPosition = facing * Vector3.forward * Mathf.Max(0.1f, distance);
        transform.localRotation = facing * Quaternion.Euler(-facingPitch,facingYaw,0); // The built-in Quad's visible face points along local -Z.
        SetMagnified(Magnified);
    }
}
