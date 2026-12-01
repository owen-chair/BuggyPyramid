
using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class Factory_Button : UdonSharpBehaviour
{
    // For local collision press state
    public bool m_ButtonPressed = false;

    // For global networked state
    public bool m_ButtonTriggered = false;

    [System.NonSerialized]
    public Vector3 m_ButtonStartPosition;
    public Vector3 m_ButtonPressedPositionOffset = new Vector3(0f, -0.134f, 0f);

    [System.NonSerialized]
    private bool _buttonStartPositionInitialized;

    private void _EnsureStartPositionCached()
    {
        if (_buttonStartPositionInitialized) { return; }
        this.m_ButtonStartPosition = this.transform.localPosition;
        _buttonStartPositionInitialized = true;
    }

    private void Awake()
    {
        _EnsureStartPositionCached();
    }

    void Start()
    {
        _EnsureStartPositionCached();
    }

    void OnEnable()
    {
        _EnsureStartPositionCached();
        this.m_ButtonPressed = false;
        this.m_ButtonTriggered = false;
        this.transform.localPosition = this.m_ButtonStartPosition;
    }

    private void MoveButtonToPressedPosition()
    {
        this.transform.localPosition = this.m_ButtonStartPosition + this.m_ButtonPressedPositionOffset;
    }

    [NetworkCallable]
    public void On_AnnounceButtonTriggered()
    {
        if (!this.gameObject.activeInHierarchy) return;
        if (this.m_ButtonTriggered) { return; }

        this.m_ButtonTriggered = true;

        this.MoveButtonToPressedPosition();
    }

    private void _OnLocalPlayerTriggeredButton()
    {
        if (this.m_ButtonTriggered) { return; }

        SendCustomNetworkEvent(NetworkEventTarget.All, nameof(On_AnnounceButtonTriggered));
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!this.gameObject.activeInHierarchy) return;
        if (this.m_ButtonPressed) { return; }
        if (this.m_ButtonTriggered) { return; }
        if (collision == null || collision.collider == null) { return; }

        PyramidBuggy entity = FindBuggy(collision.collider.transform);
        if (entity == null) { return; }

        // Only the player driving the vehicle should trigger the button behaviour
        if(!entity.Occupied) { return; }
        if(!entity.Piloting) { return; }

        this.m_ButtonPressed = true;
        entity.RespawnAt(entity.RespawnPoint);
        this._OnLocalPlayerTriggeredButton();
    }

    private PyramidBuggy FindBuggy(Transform collisionTransform)
    {
        if (collisionTransform == null) { return null; }
        return collisionTransform.GetComponentInParent<PyramidBuggy>();
    }
}
