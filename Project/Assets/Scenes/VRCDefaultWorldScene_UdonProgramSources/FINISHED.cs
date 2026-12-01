using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// The race is local to each rider. The scored event carries the puzzle's server
// timestamp even when the opening notification reaches a witness a little later.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FINISHED : UdonSharpBehaviour
{
    public timestarttrigger m_TimeStartTrigger;
    [Tooltip("Course order, from the pyramid to the statue chamber.")]
    public CheckpointUnlockTrigger[] checkpoints;
    public SubmitTimeBtn panel;

    [System.NonSerialized] public int elapsedMilliseconds;
    [System.NonSerialized] public bool qualified;

    // The same slots drive the two columns on the finish tablet.
    public const int PlateFall = 0, RampFall = 1, AxeFall = 2, DrumFall = 3;
    public const int GalleryFall = 4, AscentFall = 5, GuardianFall = 6, OtherFall = 7;
    public const int BoulderWreck = 8, PressWreck = 9, AxeWreck = 10, OtherWreck = 11, StatueReset = 12;
    public PyramidBuggy[] courseVehicles;
    [System.NonSerialized] public int[] counts = new int[StatueReset + 1];
    private bool _statsClosed, _namedFootFall;
    private int _lastFall = -1;
    private float _lastFallTime = -10f;

    private int _finishCheckpoints;

    private CheckpointUnlockTrigger _room;
    private int _roomIndex, _markersPassed, _timedRooms, _entryStartMilliseconds;
    private bool _enteredOnClock, _hasRouteSample;
    private VRCPlayerApi _rider;
    private Transform _marker;
    private Vector3 _markerOrigin, _markerNormal, _previousPosition;
    private float _previousSampleTime;

    private void Start()
    {
        SelectRoom();
        for (int i = 0; courseVehicles != null && i < courseVehicles.Length; i++)
        {
            PyramidBuggy car = courseVehicles[i];
            if (!car) continue;
            car.runStatistics = this;
            if (car.Piloting) car.RefreshDriverClock();
        }
    }

    private void SelectRoom()
    {
        // A staff shortcut can open several travel buttons before this behaviour starts.
        while (checkpoints != null && _roomIndex < checkpoints.Length && checkpoints[_roomIndex] && checkpoints[_roomIndex]._unlocked)
            _roomIndex++;
        _room = checkpoints != null && _roomIndex < checkpoints.Length ? checkpoints[_roomIndex] : null;
        RestartRoomApproach();
    }

    public void RestartRoomApproach()
    {
        _markersPassed = 0;
        _enteredOnClock = false;
        _hasRouteSample = false;
        SetRouteMarker(_room ? _room.entranceMarker : null);
    }

    private void SetRouteMarker(Transform marker)
    {
        _marker = marker;
        if (!marker) return;
        _markerOrigin = marker.position;
        _markerNormal = marker.forward;
    }

    private void LateUpdate()
    {
        if (_room) SampleRider();
    }

    private void SampleRider()
    {
        if (!Utilities.IsValid(_rider)) _rider = Networking.LocalPlayer;
        if (!Utilities.IsValid(_rider)) return;
        // The local player root follows every station, including a remote owner's buggy.
        Vector3 position = _rider.GetPosition();
        float now = Time.realtimeSinceStartup;
        if (_hasRouteSample)
        {
            Vector3 travel = position - _previousPosition;
            // A generous bound on a single position discontinuity, with room for a
            // seat change and hitches. Top gear is 72 m/s. There is no room time limit.
            float reach = 8f + 160f * (now - _previousSampleTime);
            if (travel.sqrMagnitude > reach * reach) RestartRoomApproach();
            else if (_marker)
            {
                float from = Vector3.Dot(_previousPosition - _markerOrigin, _markerNormal);
                float to = Vector3.Dot(position - _markerOrigin, _markerNormal);
                if (from < 0f && to >= 0f)
                {
                    // Intersect the actual frame segment so a fast buggy can clear a thin gate.
                    Vector3 at = _marker.InverseTransformPoint(_previousPosition + travel * (from / (from - to)));
                    if (Mathf.Abs(at.x) <= .5f && Mathf.Abs(at.y) <= .5f)
                    {
                        _markersPassed++;
                        if (_markersPassed == 1)
                        {
                            _enteredOnClock = m_TimeStartTrigger && m_TimeStartTrigger.m_HasStarted;
                            if (_enteredOnClock) _entryStartMilliseconds = m_TimeStartTrigger.startMilliseconds;
                            SetRouteMarker(_room.approachMarker);
                        }
                        else SetRouteMarker(null);
                    }
                }
            }
        }
        _previousPosition = position;
        _previousSampleTime = now;
        _hasRouteSample = true;
    }

    public bool CanClaimCheckpoint(CheckpointUnlockTrigger checkpoint)
    {
        if (!checkpoint || _room != checkpoint) return false;
        SampleRider(); // A physics trigger can arrive before LateUpdate.
        return _markersPassed == 2;
    }

    public void CheckpointOpened(CheckpointUnlockTrigger checkpoint, bool rodeThroughExit)
    {
        if (!checkpoint || _room != checkpoint) return;
        if (rodeThroughExit && _markersPassed == 2 && !_statsClosed && _enteredOnClock &&
            m_TimeStartTrigger && m_TimeStartTrigger.m_HasStarted && m_TimeStartTrigger.startMilliseconds == _entryStartMilliseconds)
            _timedRooms++;
        _roomIndex++;
        SelectRoom();
    }

    public int ReachedCheckpoints()
    {
        if (_statsClosed) return _finishCheckpoints;
        int reached = 0;
        for (int i = 0; checkpoints != null && i < checkpoints.Length; i++)
            if (checkpoints[i] && checkpoints[i]._unlocked) reached++;
        return reached;
    }

    public void CountIncident(int kind)
    {
        if (!_statsClosed && kind >= BoulderWreck && kind <= StatueReset) counts[kind]++;
    }

    public void CountFall(int kind)
    {
        if (_statsClosed || kind < PlateFall || kind > OtherFall) return;
        // A chassis can enter the room volume and the world safety plane on
        // the same physics step. Keep the more informative of the two.
        if (Time.time - _lastFallTime < .65f)
        {
            if (kind == _lastFall || kind == OtherFall) return;
            if (_lastFall == OtherFall) counts[OtherFall]--;
        }
        counts[kind]++;
        _lastFall = kind;
        _lastFallTime = Time.time;
    }

    public void EnterFootVoid(int kind)
    {
        if (_statsClosed || kind < PlateFall || kind > OtherFall) return;
        // The vehicle owner reports its occupants together at the accepted reset.
        for (int i = 0; courseVehicles != null && i < courseVehicles.Length; i++)
        {
            PyramidBuggy car = courseVehicles[i];
            if (car && (car.InVehicle || car.Piloting || car.Passenger)) return;
        }
        if (kind == OtherFall && _namedFootFall) return;
        _namedFootFall = kind != OtherFall;
        CountFall(kind);
    }

    public void EndFootFall() { _namedFootFall = false; }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal) return;
        EndFootFall();
        RestartRoomApproach();
    }

    public void RecordEyeOpening(int cueMilliseconds)
    {
        if (!_statsClosed)
        {
            _finishCheckpoints = ReachedCheckpoints();
            _statsClosed = true;
        }
        if (elapsedMilliseconds > 0 || !m_TimeStartTrigger || !m_TimeStartTrigger.m_HasStarted) return;
        // Subtract in the same wrapping 32-bit clock used for the boarding cue.
        int elapsed = cueMilliseconds - m_TimeStartTrigger.startMilliseconds;
        if (elapsed <= 0) return;

        elapsedMilliseconds = elapsed;
        qualified = checkpoints != null && checkpoints.Length > 0 &&
                    _finishCheckpoints == checkpoints.Length && _timedRooms == checkpoints.Length;

        // The local witness owns their score. Only their occupied driver's station
        // publishes this exact value, even if the notification was delayed.
        for (int i = 0; courseVehicles != null && i < courseVehicles.Length; i++)
            if (courseVehicles[i] && courseVehicles[i].Piloting) courseVehicles[i].RefreshDriverClock();
        if (panel) panel.RefreshTime();
    }
}
