using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// One unsynchronised preference per local player. Only the piloted buggy publishes
// its effective mode and actual gear to passengers and observers.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class BuggyDriveSettings : UdonSharpBehaviour
{
    public PyramidBuggy[] vehicles;
    public TMP_Text platformTitle, steeringHelp, automaticLabel, manualLabel;
    public TMP_Text[] automaticBindings, manualBindings;
    public UnityEngine.UI.Button automaticButton, manualButton;
    [System.NonSerialized] public bool manualMode;
    private bool _platformDrawn, _showingVR;

    private void Start()
    {
        for (int i = 0; i < vehicles.Length; i++)
        {
            if (!vehicles[i]) continue;
            vehicles[i].driveSettings = this;
            vehicles[i].ApplyDrivingPreference();
        }
        RefreshPlatform();
        ShowSelection();
    }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) RefreshPlatform();
    }

    private void RefreshPlatform()
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player)) return;
        bool vr = player.IsUserInVR();
        if (_platformDrawn && _showingVR == vr) return;
        _platformDrawn = true;
        _showingVR = vr;
        platformTitle.text = vr ? "VR controls" : "Desktop controls";
        steeringHelp.text = vr ? "Grip the wheel to steer. Touch and hold the silver mode button for 2 s."
                               : "Steer with A / D or arrows. Aim at the silver mode button and hold left click for 2 s.";
        string accelerate = vr ? "Right trigger" : "W / Up arrow";
        string brake = vr ? "Left trigger" : "S";
        string handbrake = vr ? "Left grip on lever" : "Space";
        string reset = vr ? "Hold RESET (2 s)" : "Hold T (2 s)";
        automaticBindings[0].text = accelerate;
        automaticBindings[1].text = brake;
        automaticBindings[2].text = "Keep brake held";
        automaticBindings[3].text = handbrake;
        automaticBindings[4].text = reset;
        manualBindings[0].text = accelerate;
        manualBindings[1].text = brake;
        manualBindings[2].text = vr ? "Right stick up/down" : "E / Q";
        manualBindings[3].text = handbrake;
        manualBindings[4].text = reset;
    }

    public void SelectAutomatic() { SetManualMode(false); }
    public void SelectManual() { SetManualMode(true); }

    public void SetManualMode(bool manual)
    {
        if (manualMode == manual) return;
        manualMode = manual;
        ShowSelection();
        for (int i = 0; i < vehicles.Length; i++)
            if (vehicles[i] && vehicles[i].Piloting) vehicles[i].ApplyDrivingPreference();
    }

    private void ShowSelection()
    {
        PaintChoice(automaticButton, automaticLabel, !manualMode, "Auto selected", "Select auto");
        PaintChoice(manualButton, manualLabel, manualMode, "Manual selected", "Select manual");
    }

    private void PaintChoice(UnityEngine.UI.Button button, TMP_Text label, bool selected, string current, string action)
    {
        button.interactable = !selected;
        button.image.color = selected ? new Color32(230, 186, 112, 255) : new Color32(51, 70, 72, 255);
        label.color = selected ? new Color32(18, 31, 34, 255) : new Color32(251, 245, 226, 255);
        label.text = selected ? current : action;
    }
}
