using UdonSharp;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AfterimageLane : UdonSharpBehaviour
{
    public AfterimageCrossing crossing;
    public int lane;

    public override void OnStationEntered(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) crossing.EnterFloat(lane);
    }

    public override void OnStationExited(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) crossing.ExitFloat(lane);
    }
}
