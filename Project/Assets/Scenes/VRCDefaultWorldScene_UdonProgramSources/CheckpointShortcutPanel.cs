using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class CheckpointShortcutPanel : UdonSharpBehaviour
{
    public GameObject m_CheckpointShortcutBox;

    [Tooltip("Checkpoint triggers in the order printed on the buttons, starting with 1.")]
    public CheckpointUnlockTrigger[] m_Checkpoints;

    public static bool CanUse(VRCPlayerApi player)
    {
        // The last character is Cyrillic small u (U+0443).
        return Utilities.IsValid(player) && player.displayName == "Blobb\u0443";
    }

    private void Start()
    {
        m_CheckpointShortcutBox.SetActive(CanUse(Networking.LocalPlayer));
        SendCustomEventDelayedSeconds(nameof(_FinishLocalAccessCheck), 2f);
    }

    public void _FinishLocalAccessCheck()
    {
        bool allowed = CanUse(Networking.LocalPlayer);
        m_CheckpointShortcutBox.SetActive(allowed);
        if (!allowed) Destroy(gameObject); // Includes the hidden stone, its colliders and all seven buttons.
    }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (player.isLocal)
        {
            m_CheckpointShortcutBox.SetActive(CanUse(player));
        }
    }

    public void _SelectCheckpoint(int number)
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player) || !CanUse(player)) { return; }
        if (number < 1 || number > m_Checkpoints.Length) { return; }

        CheckpointUnlockTrigger destination = m_Checkpoints[number - 1];
        CheckpointTeleportBtn button = destination.m_CheckpointBtn.GetComponent<CheckpointTeleportBtn>();
        if (button == null || button.m_Target == null) { return; }

        UnlockThrough(number);
        button.Interact();
    }

    public void _VisitEye(EyeShortcutArrival arrival)
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player) || !CanUse(player) || arrival == null) return;

        arrival.SendCustomNetworkEvent(NetworkEventTarget.All, nameof(EyeShortcutArrival.StartTestRide), Networking.GetServerTimeInMilliseconds());
    }

    private void UnlockThrough(int number)
    {
        for (int i = 0; i < number; i++)
        {
            if (!m_Checkpoints[i]._unlocked)
            {
                m_Checkpoints[i]._UnlockLocally();
            }
        }
    }
}
