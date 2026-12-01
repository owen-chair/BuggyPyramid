using UdonSharp;
using UnityEngine;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class CheckpointShortcutButton : UdonSharpBehaviour
{
    public CheckpointShortcutPanel m_Panel;
    [Min(1)] public int m_CheckpointNumber = 1;

    [Tooltip("Assign the Eye landing on the finale button only.")]
    public EyeShortcutArrival m_EyeArrival;

    public override void Interact()
    {
        if (m_EyeArrival != null) m_Panel._VisitEye(m_EyeArrival);
        else m_Panel._SelectCheckpoint(m_CheckpointNumber);
    }
}
