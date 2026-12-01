using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;

// This marker lives with the crossing. The spawn kiosk is culled as soon as the player leaves.
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class EyeShortcutArrival : UdonSharpBehaviour
{
    public AfterimageSeats m_Seats;
    public OcclusionManager m_Rooms;

    private const int BoardingWindowMs = 10000;
    private int _cue;
    private bool _pending;
    private float _deadline;

    [NetworkCallable]
    public void StartTestRide(int cue)
    {
        if (!CheckpointShortcutPanel.CanUse(NetworkCalling.CallingPlayer) || Time.time < _deadline || m_Seats.crossing.HasFloat()) return;
        int ageMs = Networking.GetServerTimeInMilliseconds() - cue;
        if (ageMs < -1000 || ageMs >= BoardingWindowMs) return;

        _cue = cue;
        _pending = true;
        _deadline = Time.time + (BoardingWindowMs - ageMs) * .001f;
        _TeleportToLedge();
    }

    public void _TeleportToLedge()
    {
        if (!IsPending()) return;
        if (m_Seats.ExitLocalVehicle())
        {
            SendCustomEventDelayedFrames(nameof(_TeleportToLedge), 1);
            return;
        }

        VRCPlayerApi player = Networking.LocalPlayer;
        player.SetVelocity(Vector3.zero);
        player.TeleportTo(transform.position, transform.rotation, VRC_SceneDescriptor.SpawnOrientation.AlignPlayerWithSpawnPoint, false);
        m_Rooms._TickInternal();
        SendCustomEventDelayedFrames(nameof(_OpenOnArrival), 1);
    }

    public void _OpenOnArrival()
    {
        if (!IsPending()) return;
        if (m_Seats.InChamber(Networking.LocalPlayer))
        {
            if (!m_Seats.eye.gameObject.activeInHierarchy) m_Rooms._TickInternal();
            if (m_Seats.eye.gameObject.activeInHierarchy)
            {
                _pending = false;
                m_Seats.eye._PlayOpening();
                // Each client already received the test cue. Reserve its seat for that same departure.
                m_Seats.BoardTestRide(_cue);
                return;
            }
        }
        SendCustomEventDelayedFrames(nameof(_OpenOnArrival), 1);
    }

    private bool IsPending()
    {
        if (Time.time >= _deadline || !Utilities.IsValid(Networking.LocalPlayer)) _pending = false;
        return _pending;
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal)
        {
            _pending = false;
            _deadline = 0f;
        }
    }
}
