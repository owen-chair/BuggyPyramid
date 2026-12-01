using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class AfterimageSeats : UdonSharpBehaviour
{
    public PyramidBuggy[] vehicles;
    public AfterimageCrossing crossing;
    public eyeofhorusd eye;
    public FINISHED finishClock;
    [Tooltip("Interior of the Eye chamber in this object's local space, between the entrance and exit thresholds.")]
    public Bounds witnessRoom;

    // The owner allocates each moving station once. Every client animates the same
    // station from its server epoch, including observers who join during a crossing.
    [UdonSynced] private int[] _riderIds = { -1, -1, -1, -1, -1, -1, -1, -1 };
    [UdonSynced] private int[] _startTimes = new int[8];
    private const int ChimeMs = 3000;
    private const int InviteWindowMs = 10000;
    private const int SameOpeningMs = 3500;
    private bool _waiting, _returnUnused, _heardOpening, _hasRespawned;
    private int _cue, _lastRespawn;

    public bool InChamber(VRCPlayerApi player)
    {
        return Utilities.IsValid(player) && witnessRoom.Contains(transform.InverseTransformPoint(player.GetPosition()));
    }

    // Only the transition to a fully lit Eye calls this. An already-open, re-culled
    // room or a late join never replays the invitation.
    public void _SignalOpening()
    {
        if (InChamber(Networking.LocalPlayer) && !_waiting)
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(WitnessOpening), Networking.GetServerTimeInMilliseconds());
    }

    [NetworkCallable]
    public void WitnessOpening(int cue)
    {
        AcceptOpening(cue, true);
    }

    public void BoardTestRide(int cue)
    {
        AcceptOpening(cue, false);
    }

    private void AcceptOpening(int cue, bool puzzleSolved)
    {
        int age = Networking.GetServerTimeInMilliseconds() - cue;
        if (age < -1000 || age > InviteWindowMs || _waiting || crossing.HasFloat()) return;
        if ((_heardOpening && cue - _cue <= SameOpeningMs) || (_hasRespawned && cue - _lastRespawn < 0)) return;
        if (!InChamber(Networking.LocalPlayer)) return;

        _heardOpening = true;
        _cue = cue;
        _waiting = true;
        _returnUnused = false;
        if (puzzleSolved && finishClock != null) finishClock.RecordEyeOpening(cue);
        // Nearby clients can disagree on the last few degrees of statue yaw.
        // All actual witnesses get the opening chime and the same departure.
        eye._RevealForCrossing();
        _RequestFloat();
    }

    public void _RequestFloat()
    {
        if (!_waiting) return;
        if (Networking.GetServerTimeInMilliseconds() - _cue > InviteWindowMs)
        {
            _waiting = false;
            _returnUnused = true;
            return;
        }
        SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(ReserveLane), _cue);
        if (_waiting) SendCustomEventDelayedSeconds(nameof(_RequestFloat), 1.5f);
    }

    [NetworkCallable(maxEventsPerSecond: 16)]
    public void ReserveLane(int cue)
    {
        VRCPlayerApi rider = NetworkCalling.CallingPlayer;
        if (!Networking.IsOwner(gameObject) || !Utilities.IsValid(rider)) return;
        int now = Networking.GetServerTimeInMilliseconds();
        if (now - cue < -1000 || now - cue > InviteWindowMs) return;

        int lane = -1;
        int start = cue + ChimeMs;
        int leaseMs = Mathf.CeilToInt(crossing.score.clip.length * 1000f) + 2000;
        for (int i = 0; i < _riderIds.Length; i++)
        {
            if (_riderIds[i] < 0 || now - _startTimes[i] > leaseMs || !Utilities.IsValid(VRCPlayerApi.GetPlayerById(_riderIds[i])))
            {
                if (lane < 0) lane = i;
                continue;
            }
            if (_riderIds[i] == rider.playerId)
            {
                // A retry can reach a new owner before its last manifest was delivered.
                RequestSerialization();
                return;
            }
            if (Mathf.Abs(_startTimes[i] - (cue + ChimeMs)) <= SameOpeningMs) start = _startTimes[i];
        }
        if (lane < 0) return;
        _riderIds[lane] = rider.playerId;
        _startTimes[lane] = start;
        Publish();
    }

    private void Publish()
    {
        ApplyManifest();
        RequestSerialization();
    }

    public override void OnDeserialization() { ApplyManifest(); }

    private void ApplyManifest()
    {
        crossing.SetFloatManifest(_riderIds, _startTimes);
        VRCPlayerApi local = Networking.LocalPlayer;
        if ((!_waiting && !_returnUnused) || !Utilities.IsValid(local)) return;
        for (int i = 0; i < _riderIds.Length; i++)
        {
            if (_riderIds[i] != local.playerId || Mathf.Abs(_startTimes[i] - (_cue + ChimeMs)) > SameOpeningMs) continue;
            _waiting = false;
            if (_returnUnused)
            {
                _returnUnused = false;
                CancelReservation(_startTimes[i]);
                return;
            }
            // Boarding is deferred to Update, outside network deserialization.
            crossing.ScheduleFloat(i, _startTimes[i]);
            return;
        }
    }

    public void CancelReservation(int start)
    {
        SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(ReleaseLane), start);
    }

    [NetworkCallable(maxEventsPerSecond: 16)]
    public void ReleaseLane(int start)
    {
        VRCPlayerApi rider = NetworkCalling.CallingPlayer;
        if (!Networking.IsOwner(gameObject) || !Utilities.IsValid(rider)) return;
        for (int i = 0; i < _riderIds.Length; i++)
        {
            if (_riderIds[i] != rider.playerId || _startTimes[i] != start) continue;
            _riderIds[i] = -1;
            Publish();
            return;
        }
    }

    public override void OnPlayerLeft(VRCPlayerApi player)
    {
        if (!Networking.IsOwner(gameObject) || !Utilities.IsValid(player)) return;
        for (int i = 0; i < _riderIds.Length; i++)
        {
            if (_riderIds[i] != player.playerId) continue;
            _riderIds[i] = -1;
            Publish();
            return;
        }
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal) return;
        if (_waiting)
        {
            // A grant can already be in transit. Return it when the manifest arrives.
            _waiting = false;
            _returnUnused = true;
        }
        _hasRespawned = true;
        _lastRespawn = Networking.GetServerTimeInMilliseconds();
    }

    public bool ExitLocalVehicle()
    {
        for (int i = 0; i < vehicles.Length; i++)
        {
            PyramidBuggy car = vehicles[i];
            if (car != null && car.MySeat >= 0 && car.ExitStation()) return true;
        }
        return false;
    }
}
