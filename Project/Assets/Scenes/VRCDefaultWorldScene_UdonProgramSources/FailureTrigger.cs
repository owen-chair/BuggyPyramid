using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

public class FailureTrigger : UdonSharpBehaviour
{
    [Header("Local run statistics")]
    public FINISHED runStatistics;
    [Tooltip("Finish-tablet fall category. The world void only observes falls.")]
    public int fallKind = -1;
    private Collider _voidVolume;

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (runStatistics && Utilities.IsValid(player) && player.isLocal)
            runStatistics.EnterFootVoid(fallKind);
    }

    public override void OnPlayerTriggerExit(VRCPlayerApi player)
    {
        if (!runStatistics || fallKind == FINISHED.OtherFall || !Utilities.IsValid(player) || !player.isLocal) return;
        if (!_voidVolume) _voidVolume = GetComponent<Collider>();
        // Falling out of the bottom is still the same fall. A climb or teleport
        // back above the trigger starts a new attempt.
        if (_voidVolume && player.GetPosition().y >= _voidVolume.bounds.center.y)
            runStatistics.EndFootFall();
    }

    [Header("Respawn Points")]
    [Tooltip("4 respawn points (or more). A random one will be chosen each time.")]
    public Transform[] m_RespawnPoints;

    [Header("Behavior")]
    [Tooltip("If true, only the current owner of the vehicle will perform the teleport. Prevents non-owners from fighting the owner's simulation.")]
    public bool m_OnlyOwnerTeleports = true;

    [Tooltip("Seconds to ignore repeated colliders from the same vehicle.")]
    public float m_CooldownSeconds = 0.5f;

    [Tooltip("How close another PyramidBuggy must be to count a respawn point as occupied.")]
    public float m_OccupiedCheckRadius = 5f;

    [Tooltip("Layers to consider when checking whether a respawn point is occupied.")]
    public LayerMask m_OccupiedCheckLayers = ~0;

    // Four buggies share these volumes. Debounce each chassis independently.
    private PyramidBuggy[] _recentCars = new PyramidBuggy[4];
    private float[] _recentTimes = new float[4];
    private int _nextCar;

    public void OnTriggerEnter(Collider other)
    {
        if (other == null) return;
        bool worldVoid = runStatistics && fallKind == FINISHED.OtherFall;
        if (!worldVoid && (m_RespawnPoints == null || m_RespawnPoints.Length == 0)) return;

        // Per your setup: colliders belong to the vehicle, and the parent/root has PyramidBuggy.
        PyramidBuggy entity = other.GetComponentInParent<PyramidBuggy>();
        if (entity == null) return;

        if (m_OnlyOwnerTeleports && !Networking.IsOwner(entity.gameObject)) return;

        for (int i = 0; i < _recentCars.Length; i++)
            if (_recentCars[i] == entity && Time.time - _recentTimes[i] < m_CooldownSeconds) return;

        if (worldVoid)
        {
            RememberFall(entity);
            if (Networking.IsOwner(entity.gameObject)) entity.ReportOccupiedFall(fallKind);
            return;
        }
        Transform chosen = _PickRespawnPoint(entity);
        if (chosen == null) return;

        RememberFall(entity);
        if (runStatistics && Networking.IsOwner(entity.gameObject)) entity.ReportOccupiedFall(fallKind);

        entity.RespawnAt(chosen);
    }

    private void RememberFall(PyramidBuggy car)
    {
        _recentCars[_nextCar] = car;
        _recentTimes[_nextCar] = Time.time;
        _nextCar = (_nextCar + 1) % _recentCars.Length;
    }

    private Transform _PickRespawnPoint(PyramidBuggy ignoreEntity)
    {
        // Try to find a non-null, unoccupied point. If all are occupied, fall back to the first non-null.
        int len = m_RespawnPoints != null ? m_RespawnPoints.Length : 0;
        if (len <= 0) return null;

        bool[] tried = new bool[len];
        int triedCount = 0;
        Transform firstNonNull = null;

        while (triedCount < len)
        {
            int i = Random.Range(0, len);
            if (tried[i]) continue;
            tried[i] = true;
            triedCount++;

            Transform p = m_RespawnPoints[i];
            if (p == null) continue;
            if (firstNonNull == null) firstNonNull = p;

            if (!_IsRespawnPointOccupied(p, ignoreEntity))
                return p;
        }

        return firstNonNull;
    }

    private bool _IsRespawnPointOccupied(Transform point, PyramidBuggy ignoreEntity)
    {
        if (point == null) return true;
        float r = Mathf.Max(0.01f, m_OccupiedCheckRadius);

        Collider[] hits = Physics.OverlapSphere(point.position, r, m_OccupiedCheckLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i];
            if (c == null) continue;

            PyramidBuggy e = c.GetComponentInParent<PyramidBuggy>();
            if (e != null && e != ignoreEntity)
                return true;
        }

        return false;
    }
}
